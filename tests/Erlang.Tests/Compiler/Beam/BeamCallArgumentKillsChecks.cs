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

    private const string WrongRowPlan = "Range values, checked pair projections and dynamic row formatting require distinct live slots.";
    private const string WrongRangePlan = "The binary position, counter type or private append proof is missing.";

    private static object CompileRange(string source)
    {
        var directory = Directory.CreateTempSubdirectory("erlang-range-");
        try
        {
            var path = Path.Combine(directory.FullName, "range_folds.erl");
            File.WriteAllText(path, source + "\n");
            var profile = new BeamReleaseBuildProfile(
                "10.0.4",
                path,
                directory.FullName,
                [],
                ["inline"],
                EmitDocumentation: false
            );

            return Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void VerifyRangePlans()
    {
        const string source = """
            -module(range_folds).
            -export([read/1,seek/2,mark/3,print/2,convert/2,render/4,show/3]).
            render(F,P,[{empty,M,E}|T],O) ->
                R={empty,probe:build("plain",[F,P,M:describe(E)])},
                [R|render(F,P,T,O)];
            render(F,P,[{K,M,E}|T],O) ->
                A=K,B=A,S=snippet(F,A,B,O),
                R=probe:build("extended",[F,probe:location(A),P,M:describe(E),S]),
                L=A,[{{F,L},R}|render(F,P,T,O)];
            render(_,_,[],_) -> [].
            show(F,[{empty,M,E}|T],O) ->
                probe:print("short",[F,M:describe(E)]),show(F,T,O);
            show(F,[{K,M,E}|T],O) ->
                A=K,B=A,S=snippet(F,A,B,O),
                probe:print("long",[F,probe:location(A),M:describe(E),S]),show(F,T,O);
            show(_,[],_) -> done.
            snippet(F,A,B,O) ->
                case probe:flag(skip,O) of true -> ""; false -> region(F,A,B) end.
            region(F,A,B) when is_integer(A) -> region(F,{A,2},B);
            region(F,A,B) when is_integer(B) -> region(F,A,{B,-2});
            region(F,{A,I},{B,J}) ->
                case probe:read(F) of
                    {yes,Bin} ->
                        C=case probe:encoding(Bin) of missing -> probe:default(); V -> V end,
                        D=if A=:=B -> 1; true -> 2 end,
                        case scan(Bin,4,A-D) of
                            {found,S} -> window(S,C,A,I,B,J,D);
                            missing -> ""
                        end;
                    {no,_} -> ""
                end.
            window(S,C,A,I,B,J,D) ->
                case collect(S,C,A-D,B+D) of
                    [] -> "";
                    L ->
                        Short=case length(L)=<5+D of
                            true -> L;
                            false ->
                                X=lists:sublist(L,1+D),
                                Y=lists:reverse(lists:sublist(lists:reverse(L),2+D)),
                                X++[{1,"!"}]++Y
                        end,
                        R=visit(Short,A,I,B,J),
                        [[print(K,V) || {K,V} <:- R],33]
                end.
            collect(<<>>,_,_,_) -> [];
            collect(S,C,N,K) when N=<K ->
                {H,T}=split(S,<<>>),
                [{N,convert(H,C)}|collect(T,C,N+1,K)];
            collect(_,_,_,_) -> [].
            visit([{K,V}=P|T],A,I,B,J) when K=:=A,B=:=A ->
                Z=mark(V,I,J),expand(Z,P,T,A,I,B,J);
            visit([{K,V}=P|T],A,I,B,J) when K=:=A ->
                Z=mark(V,I,probe:size(V)+2),expand(Z,P,T,A,I,B,J);
            visit([{_K,_V}=P|T],A,I,B,J) ->
                [P|visit(T,A,I,B,J)];
            visit([],_,_,_,_) -> [].
            expand([],P,T,A,I,B,J) -> [P|visit(T,A,I,B,J)];
            expand(Z,{K,_}=P,T,A,I,B,J) -> [P,{-K,Z}|visit(T,A,I,B,J)].
            read(B) -> split(B,<<>>).
            seek(B,N) -> scan(B,4,N-2).
            scan(B,N,N) -> {found,B};
            scan(<<7,T/binary>>,A,B) -> scan(T,A+2,B);
            scan(<<19,7,T/binary>>,A,B) -> scan(T,A+2,B);
            scan(<<_,T/binary>>,A,B) -> scan(T,A,B);
            scan(<<>>,_,_) -> missing.
            split(<<7,T/binary>>,A) -> {A,T};
            split(<<19,7,T/binary>>,A) -> {A,T};
            split(<<H,T/binary>>,A) -> split(T,<<A/binary,H>>);
            split(<<>>,A) -> {A,<<>>}.
            mark(_,A,B) when B<A -> [];
            mark(L,A,A) -> mark(L,A,A+1);
            mark(L,A,B) -> pad(L,A,B,2).
            pad([12|T],A,B,I) when I<A -> [12|pad(T,A,B,I+1)];
            pad([_|T],A,B,I) when I<A -> [33|pad(T,A,B,I+1)];
            pad(_,_,B,I) -> fill(I,B).
            fill(I,B) when I<B -> [64|fill(I+1,B)];
            fill(_,_) -> "".
            print(N,T) -> {S,W}=size_text(N),["#",probe:format("~p",[W,S]),T,"!"].
            size_text(N) ->
                S=integer_to_list(abs(N)),W=max(3,length(S)),
                if N<0 -> {"",W}; true -> {S,W} end.
            convert(B,E) ->
                case probe:decode(B,E) of
                    S when is_list(S) -> S;
                    {bad,S,_} -> S;
                    {partial,S,_} -> S
                end.
            """;
        object code = CompileRange(source);
        if (!Body("scan").Any(i => Opcode(i) == SelectValue)
            || Body("split").Count(i => Opcode(i) == SetBinaryPosition) != 4
            || Body("pad").Any(i => Opcode(i) == TailLocalCall)
            || !Body("convert").Any(i => Opcode(i) == SelectValue)
            || Body("print").Any(i => Opcode(i) == BadMatch)
            || Body("size_text").Count(i => Opcode(i) == Return) != 2)
        {
            throw new InvalidOperationException(WrongRangePlan);
        }

        var mapper = Items(code, "Functions").Select(fn => (string)Property(fn, "Name"))
            .Single(name => name.StartsWith("-window/", StringComparison.Ordinal));
        var interval = Body("region");
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        var limit = Items(Body("fill").Single(i => Opcode(i) == IsLess), "Operands").Last();
        if (Property(limit, "TypeIndex") is not int index || (long)Property(types[index], "Minimum") != 2
            || !types.Any(entry => (byte)Property(entry, "SizeUnit") == BitSyntaxDefaults.BinaryUnit))
        {
            throw new InvalidOperationException(WrongRangePlan);
        }

        if (Body("render").Count(i => Opcode(i) == TrimFrame) != 4
            || Body("show").Count(i => Opcode(i) == TrimFrame) != 3
            || Body("window").Any(i => Opcode(i) == BadMatch)
            || Body("collect").Any(i => Opcode(i) == BadMatch)
            || !Body("visit").Any(i => Opcode(i) == TrimFrame)
            || Body("expand").Count(i => Opcode(i) == Return) != 2
            || Body(mapper).Count(i => Opcode(i) == GetTupleElement) != 2
            || Body(mapper).Any(i => Opcode(i) == IsTuple)
            || Array.FindIndex(interval, i => Opcode(i) == GetTupleElement) > Array.FindLastIndex(interval, i => Opcode(i) == IsTuple
                && Value(Items(i, "Operands").Last()) == 2))
        {
            throw new InvalidOperationException(WrongRowPlan);
        }

        code = CompileRange(source.Replace("-export([read", "-export([split/2,visit/5,read", StringComparison.Ordinal));
        if (!Body(mapper).Any(i => Opcode(i) == IsTuple))
        {
            throw new InvalidOperationException(WrongRowPlan);
        }

        if (Items(Property(code, "Structure"), "Atoms").Cast<string>().Contains("private_append"))
        {
            throw new InvalidOperationException(WrongRangePlan);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjection = "Projected values must survive rejection and only live bindings may span calls.";

    private static void VerifyProjectedLifetimes()
    {
        const string source = """
            -module(projection_flow).
            -export([lookup/2,request/1,post/1,scan/2,prefix/1,unknown/1,advance/1,start/0,
                     entry/2,overlap/1,guarded/1,select/2,strict/1,refresh/2]).
            lookup(L,K) ->
                case lists:keyfind(K,1,L) of
                    false -> missing;
                    {K,N} when N =< 2 -> K;
                    {K,N} when N > 2 -> list_to_atom(lists:concat([K,N-2]))
                end.
            scan([],K) -> K;
            scan([{K,D}|_],K) -> list_to_atom(lists:concat([K,D]));
            scan([_|T],K) -> scan(T,K).
            refresh(L,K) ->
                case lists:keyfind(K,1,L) of
                    false -> [{K,2}|L];
                    {K,N} -> T=lists:keydelete(K,1,L), [{K,N+2}|T]
                end.
            request(A) ->
                P=get(worker), R=monitor(process,P), P ! {self(),A},
                receive {answer,V} -> V; {'DOWN',R,process,P,Why} -> error({stopped,Why}) end.
            post(A) -> get(worker) ! {self(),A}, ok.
            start() ->
                Me=self(),
                case get(worker) of
                    undefined -> put(worker,spawn_link(fun() -> Id=monitor(process,Me), loop({Id,Me},[]) end)), ok;
                    _ -> reset()
                end.
            reset() -> post(empty).
            loop({R,P}=Context,L) ->
                receive
                    {_,empty} -> loop(Context,[]);
                    {Who,{ask,V}} -> Who ! {answer,scan(L,V)}, loop(Context,L);
                    {_Who,{bump,V}} -> loop(Context,refresh(L,V));
                    {'DOWN',R,process,P,Why} -> exit(Why)
                end.
            prefix(A) -> bounded(lists:reverse(atom_to_list(A))).
            bounded([H|T]) -> if H < 68+1, H > 65-1 -> [H|bounded(T)]; true -> [] end.
            unknown([H|T]) -> if H < 68+1, H > 65-1 -> [H|unknown(T)]; true -> [] end.
            advance(K) -> lists:reverse(build(K,list_to_integer(K),[],0)).
            build(K,Limit,A,I) ->
                Next=I+2,
                if Next > Limit -> A;
                   true -> build(K,Limit,[list_to_atom(lists:concat([K,Next]))|A],Next)
                end.
            entry(#{left:=L,right:=R,keep:=K}=M,X) -> V=erlang:phash2({X,L,R}), maps:put(K,V,M).
            overlap(#{x:=A,y:=A}) -> erlang:phash2(A).
            guarded(#{x:=X}) when X>0 -> X;
            guarded(M) -> M.
            select(L,P) -> [I || {I,Q,_,_} <- L, Q =:= P].
            strict(L) -> [I || {I,_} <:- L].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projection_flow.erl"));
        if (Body("loop").Count(i => Opcode(i) == TrimFrame) != 3
            || Body("loop").Any(i => Opcode(i) == GetTupleElement && (string)Property(Items(i, "Operands").First(), "Kind") == "y")
            || Body("request").Count(i => Opcode(i) == RemoveMessage) != 2
            || !Body("post").Any(i => Opcode(i) == Swap)
            || !Body("scan").Any(i => Opcode(i) == GetList && Value(Items(i, "Operands").Last()) == 0)
            || Body("bounded").Count(i => Opcode(i) == IsGreaterOrEqual) != 2
            || Body("unknown").Count(i => Opcode(i) == IsGreaterOrEqual) == 2
            || !Body("build").Any(i => Opcode(i) == AllocateHeap)
            || !Body("lookup").Any(i => Opcode(i) == CaseEnd)
            || !Body("refresh").Any(i => Opcode(i) == CaseEnd)
            || Array.FindIndex(Body("entry"), i => Opcode(i) == GetMapElements) is not > 0
            || Array.FindIndex(Body("entry"), i => Opcode(i) == GetMapElements)
                >= Array.FindIndex(Body("entry"), i => Opcode(i) is Allocate or AllocateHeap)
            || !Body("overlap").Any(i => Opcode(i) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongProjection);
        }

        code = Code(CodeGeneration.CompileBeamModule(
            source.Replace("-export([lookup", "-export([loop/2,bounded/1,lookup", StringComparison.Ordinal),
            "projection_flow.erl"));
        if (!Body("loop").TakeWhile(i => Opcode(i) != Allocate).Any(i => Opcode(i) == IsTuple)
            || Body("bounded").Count(i => Opcode(i) == IsGreaterOrEqual) == 2)
        {
            throw new InvalidOperationException(WrongProjection);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackFrame = "Callback frames and exception argument roots must follow the proven entry edges.";

    private static void VerifyCallbackFrames()
    {
        const string source = """
            -module(callback_flow).
            -export([relay/1,wrap/1,choose/2,ask/0,send/1,action/2,action/3,unsafe/1,handler/1,strict/1,
                     run/2,neg/2,finish/3]).
            choose(Name,L) ->
                Rows=[{?MODULE,fun a/1},{?MODULE,fun b/1}],
                walk(Rows,Name,clean(L)).
            a(one)->true;
            a(two)->true;
            a({other,_})->true;
            a(_)->false.
            b({three,_,_})->true;
            b(three)->true;
            b(_)->false.
            clean(L) ->
                L1=pass(L,fun a/1,x),
                pass(L1,fun b/1,y).
            pass(L,_,_) -> L.
            walk([],N,L) -> done(N,L);
            walk([{M,F}|T],N,L) ->
                case lists:any(F,L) of
                    true -> {Y,Z}=lists:partition(fun(X)->F(X) end,L), M:finish(N,Z,Y);
                    false -> walk(T,N,L)
                end.
            done(N,L)->{none,N,L}.
            finish(N,Z,Y)->{N,Z,Y}.
            ask()->try ?MODULE:action(ok,{from,self()},forever) catch exit:{missing,_}->absent end.
            send(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,_}->absent end.
            action(ok,{from,V},forever)->V.
            action(ok,{from,fail})->exit({missing,server});
            action(ok,{from,wrong})->exit({missing,server,extra});
            action(ok,{from,err})->erlang:error({missing,server});
            action(ok,{from,V})->V.
            unsafe(V)->try ?MODULE:action(ok,{from,element(1,V)}) catch error:badarg->invalid end.
            handler(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,X}->X end.
            strict(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,other}->absent end.
            run(K,L)->
                try A=flags(L,1), finish_flags(K,A)
                catch throw:invalid->Meta=[{error_info,#{cause=>invalid}}],error(badarg,[K,L],Meta);
                      error:E->Args=[K,L],error(E,Args,[{error_info,#{module=>test}}])
                end.
            flags([{flag,set}|T],A)->flags(T,A bor 1);
            flags([{flag,clear}|T],A)->flags(T,A band (bnot 1));
            flags([],A)->A;
            flags(_,_)->throw(invalid).
            finish_flags(fail,_)->throw(other);
            finish_flags(error,_)->error(oops);
            finish_flags(_,A)->A.
            neg(K,V)->try ?MODULE:action(K,-V)
                catch error:E -> Args=[K,V],error(E,Args,[{error_info,#{module=>test}}]) end.
            relay(L)->_= [action(ok,X) || {X,_} <- L], ok.
            wrap(X)->case echo(X) of {error,{busy,P}}->{ready,P}; V->V end.
            echo(X)->X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_flow.erl"));
        if (Body("wrap").Count(i => Opcode(i) == Return) != 2
            || !Body("-relay/1-lc$^0/1-0-").Any(i => Opcode(i) == GetList && Value(Items(i, "Operands").Last()) == 0)
            || !Body("choose").Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 2)
            || !Body("clean").Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 0)
            || !Body("walk").Any(i => Opcode(i) == TrimFrame)
            || Body("walk").Any(i => Opcode(i) == IsTuple)
            || !Body("-walk/3-fun-0-").Any(i => Opcode(i) == CallFunTyped)
            || !Body("a").Any(i => Opcode(i) == SelectValue)
            || !Body("b").Any(i => Opcode(i) == BifTwo)
            || !Body("ask").Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 1)
            || !Body("send").TakeWhile(i => Opcode(i) != TryEnter).Any(i => Opcode(i) == PutTuple)
            || Body("unsafe").TakeWhile(i => Opcode(i) != TryEnter).Any(i => Opcode(i) == PutTuple)
            || !Body("run").Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 3)
            || !Body("neg").Any(i => Opcode(i) == Swap)
            || Body("flags").Count(i => Opcode(i) == GcBifTwo) != 1)
        {
            throw new InvalidOperationException(WrongCallbackFrame);
        }

        code = Code(CodeGeneration.CompileBeamModule(
            source.Replace("-export([relay", "-export([walk/3,flags/2,relay", StringComparison.Ordinal),
            "callback_flow.erl"));
        if (!Body("walk").Any(i => Opcode(i) == IsTuple)
            || Body("-walk/3-fun-0-").Any(i => Opcode(i) == CallFunTyped)
            || Body("flags").Count(i => Opcode(i) == GcBifTwo) != 2)
        {
            throw new InvalidOperationException(WrongCallbackFrame);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordJoin = "Record alternatives must preserve entry arguments and projected map roots across calls.";

    private static void VerifyRecordJoins()
    {
        const string source = """
            -module(record_flow).
            -export([route/3,touch/1,finish/3,cb/1,strict/2,convert/1,build/4,look/2,apply_one/1,transition/2]).
            -record(inner,{x,y}).
            -record(outer,{info,data,kind,opt}).
            -record(s,{ref,pending}).
            route(A,#{payload:=Base}=M,B)->
                ?MODULE:finish(A,?MODULE:touch(M),
                               Base
                                  #{z=>fun ?MODULE:cb/1,a=>[tag,B,A]}).
            touch(V)->put(touched,true),V.
            finish(A,B,C)->{A,B,C}.
            cb(X)->X.
            strict(A,M)->?MODULE:finish(A,?MODULE:touch(A),M#{missing:=A}).
            convert(#{p:=K}=M) when K=:=one; K=:=two ->
                #{pair:={L,R},v:=V}=M,
                {ok,[atom_to_list(K),R,L,V]};
            convert(#{p:=K=three,extra:=A}=M) ->
                #{pair:={L,R},v:=V}=M,
                {ok,[atom_to_list(K),A,L,R,V]};
            convert(#{p:=K=three}=M) ->
                #{pair:={L,R},v:=V}=M,
                {ok,[atom_to_list(K),L,R,V]}.
            build(Kind,R,#outer{info=#inner{x=X,y=Y},data=Db,kind=T,opt=Opt},S)->
                N=?MODULE:look(Db,name),
                A=#{kind=>Kind,r=>R,x=>X,y=>Y,n=>N,s=>S},
                B=case Opt of none->A; _->A#{more=>Opt} end,
                case Kind of special->B#{type=>apply_one(T)}; _->B end.
            look(V,name)->put(looked,true),V.
            apply_one(T)->{type,T}.
            transition({notice,Ref,kind,P,_},#s{ref={active,P,Ref},pending=[{F,N}|Rest]}=S)->
                ?MODULE:look(F,name),
                NewRef=monitor(process,N),
                {updated,S#s{ref={active,N,NewRef},pending=Rest}};
            transition({notice,Ref,kind,P,_},#s{ref={active,P,Ref},pending=[]}=S)->
                {updated,S#s{ref=idle}}.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "record_flow.erl"));
        if (!Body("transition").Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 3)
            || Body("transition").Count(i => Opcode(i) == UpdateRecord) != 2
            || !Body("convert").Any(i => Opcode(i) == SelectValue)
            || Body("convert").Count(i => Opcode(i) == BadMatch) != 3
            || !Body("build").Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 4)
            || !Body("route").Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 3)
            || !Body("route").Any(i => Opcode(i) == IsMap && (string)Property(Items(i, "Operands").Last(), "Kind") == "y")
            || !Body("strict").Any(i => Opcode(i) == PutMapExact))
        {
            throw new InvalidOperationException(WrongRecordJoin);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBinaryRanges = "Byte operations must retain integer proofs, binary units and distinct remote call results.";

    private static void VerifyBinaryRanges()
    {
        const string source = """
            -module(byte_ranges).
            -export([apply_positions/4,read/2,write/2,signed_value/2,up/1,rounded/2,strict/1,local/1,other/1,
                     positions/3,change/2,either/2,both/2,overlap/2]).
            read(B,N)->
                O=N bsr 3, S=7-(N band 7),
                <<_:O/binary,V:8,_/binary>>=B,
                (V bsr S) band 1 =:= 0.
            write(B,N)->
                O=N bsr 3, S=7-(N band 7),
                <<A:O/binary,V:8,Z/binary>>=B,
                <<A/binary,(V bor (1 bsl S)):8,Z/binary>>.
            apply_positions(B,E,K,M)->L=positions(E,K,M),reduce(B,L).
            reduce(B,[])->B;
            reduce(B,[H|T])->reduce(store(B,H),T).
            store(B,N)->
                O=N bsr 3, S=7-(N band 7),
                <<A:O/binary,V:8,Z/binary>>=B,
                <<A/binary,(V bor (1 bsl S)):8,Z/binary>>.
            signed_value(B,N)->
                O=N bsr 3, S=7-(N band 7),
                <<_:O/binary,V:8/signed,_/binary>>=B,
                (V bsr S) band 1 =:= 1.
            up(X)->math:ceil(X).
            local(X)->erlang:ceil(X).
            other(X)->other_math:ceil(X).
            rounded(K,M)->
                S=round(math:floor(M/4)),
                B=binary:copy(<<7>>,S),
                #{k=>K,m=>M,data=>B}.
            strict(#{size:=M,data:=D}=Map)->
                S=round(math:ceil(M/2)),
                B=binary:copy(<<1>>,S),
                Map#{data:=B,last:=D}.
            positions(E,K,M)->
                A=erlang:phash2({E,first},M),
                B=erlang:phash2({E,next},M),
                generate(A,B,K,M,[]).
            generate(_,_,0,_,R)->R;
            generate(A,B,K,M,R)->
                V=(A+(K-1)*B) rem M,
                generate(A,B,K-1,M,[V|R]).
            change(#{data:=D,key:=K}=Map,X)->H=seed(X,K), V=join(D,H), Map#{data=>V}.
            seed(X,K)->[X,K].
            join(D,H)->{D,H}.
            either(#{a:=A,b:=B,k:=K},X)->H=seed(X,K),
                lists:all(fun(P)-> P=:=A end,H) orelse lists:any(fun(P)-> P=:=B end,H).
            both(#{a:=A,b:=B,k:=K},X)->H=seed(X,K),
                lists:all(fun(P)-> P=:=A end,H) andalso lists:any(fun(P)-> P=:=B end,H).
            overlap(#{a:=A,k:=K},X)->H=seed(X,K),
                lists:all(fun(P)-> P=:=A end,H) orelse lists:any(fun(P)-> P=:=A end,H).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "byte_ranges.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        if (!Body("read").Any(i => Opcode(i) == SkipBinaryBits)
            || !Body("write").Any(i => Opcode(i) == GetBinarySegment)
            || !Body("write").Any(i => Opcode(i) == CreateBinary)
            || !types.Any(entry => (byte)Property(entry, "SizeUnit") == BitSyntaxDefaults.BinaryUnit)
            || Body("signed_value").Any(i => Opcode(i) == SkipBinaryBits)
            || !TypedPosition("store") || TypedPosition("write")
            || !Body("up").Any(i => Opcode(i) == TailExternalCall)
            || !Body("other").Any(i => Opcode(i) == TailExternalCall)
            || !Body("local").Any(i => Opcode(i) == GcBifOne)
            || Body("rounded").Count(i => Opcode(i) == FloatConvert) != 1
            || !Body("strict").Any(i => Opcode(i) == PutMapExact)
            || Body("generate").Count(i => Opcode(i) == GcBifTwo) != 4
            || !Body("change").Any(i => Opcode(i) == TrimFrame)
            || !Body("either").Any(i => Opcode(i) == Swap)
            || !Body("both").Any(i => Opcode(i) == Swap)
            || Body("overlap").Any(i => Opcode(i) == Swap))
        {
            throw new InvalidOperationException(WrongBinaryRanges);
        }

        bool TypedPosition(string name)
        {
            object position = Items(Body(name).First(i => Opcode(i) == GcBifTwo), "Operands").ElementAt(3);

            return position.GetType().GetProperty("TypeIndex")!.GetValue(position) is int;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNumericState = "Numeric reductions, projected tuple calls and mixed mailbox scans must preserve their live roots.";

    private static void VerifyNumericState()
    {
        const string source = """
            -module(state_math).
            -export([go/1,initial/0,step/1,bound/2,mix/2,unpack/1,record_pair/1,try_one/1,checked/1,
                     join/2,clean/1,uncertain/2,split/1,process_item/1]).
            initial()->{3,5}.
            step({A,B})->
                U=(A*7) rem 11,
                V=(B*3) rem 17,
                R=V/17 - U/11,
                {R-trunc(R),{V,U}}.
            bound(N,S) when is_integer(N),N>=2 ->
                {F,T}=step(S),
                {trunc(F*N)+3,T}.
            mix(A,B)->record_pair({(abs(A) rem 31)+2,(abs(B) rem 17)+3}).
            record_pair(T)->T.
            unpack(X) when is_integer(X)->
                Y=X band 31,
                Z=(X bsr 5) bor (Y bsr 2),
                mix(Y,Z);
            unpack({Y,Z})->mix(Y,Z).
            try_one(X)->try checked(X) catch C:R:T->{caught,{C,R,clean(T)}} end.
            checked(error)->error(ouch);
            checked(X)->X.
            clean(T)->is_list(T).
            join(A,B)->{A,B}.
            uncertain(N,S) when is_integer(N),N>=1 ->
                {V,P}=split(S),
                {trunc(V*N)+2,P}.
            split(a)->{1.25,a};
            split(b)->{7,b}.
            process_item({run,M,F,A})->{answer,erlang:apply(M,F,A)};
            process_item({combine,X,L})->join(X,lists:sort(L)).
            go(P)->Server=checked(P),Ref=erlang:monitor(process,Server),loop(Server,Ref).
            loop(P,R)->
                receive
                    {msg,P,{done,V}}->
                        erlang:demonitor(R,[flush]),
                        case V of {pack,A,B}->join(A,B); _->V end;
                    {msg,P,{request,Command}}->
                        Value=try_one(Command),
                        P!{response,self(),Value},
                        loop(P,R);
                    {'DOWN',R,_,_,Why}->{end_of_service,Why}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "state_math.erl"));
        if (Body("step").Count(i => Opcode(i) == FloatSubtract) != 2
            || Body("step").Count(i => Opcode(i) == FloatDivide) != 2
            || Body("step").Count(i => Opcode(i) == TestHeap) != 2
            || !Body("bound").Any(i => Opcode(i) == FloatMultiply)
            || Body("uncertain").Any(i => Opcode(i) == FloatMultiply)
            || Body("unpack").Count(i => Opcode(i) == Swap) != 2
            || Body("mix").Any(i => Opcode(i) is Allocate or AllocateHeap)
            || !Body("try_one").Any(i => Opcode(i) == BuildStacktrace)
            || !Body("try_one").Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 2)
            || !Body("process_item").Any(i => Opcode(i) == SelectTupleArity)
            || !Body("go").Any(i => Opcode(i) == ReceiveMarkerBind)
            || Body("loop").Any(i => Opcode(i) == ReceiveMarkerUse)
            || Body("loop").Count(i => Opcode(i) == ReceiveMarkerClear) != 2)
        {
            throw new InvalidOperationException(WrongNumericState);
        }

        string escaped = source.Replace("-export([go/1", "-export([loop/2,go/1", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "state_math.erl"));
        if (Body("go").Any(i => Opcode(i) == ReceiveMarkerBind)
            || Body("loop").Any(i => Opcode(i) == ReceiveMarkerUse))
        {
            throw new InvalidOperationException(WrongNumericState);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedTags = "Nested selections must preserve tag fallback arguments, list tails and projection lifetimes.";

    private static void VerifyNestedTags()
    {
        const string source = """
            -module(grouped_data).
            -export([dispatch/3,build/4,convert/1,emit/3,prefix/1,digits/1,pair/1,trail/1]).
            dispatch(C,P,D)->
                K=23,
                {_When,Item}=P,
                case Item of
                    {alpha,_A,{X,one,Y}}->
                        H=build(K,first,X,C),
                        emit(D,K,[{title,H}|convert(Y)]),ok;
                    {alpha,_A,{X,_Op,Y}}->
                        H=build(K,second,X,C),
                        emit(D,K,[{title,H},{body,Y}]),done;
                    {beta,_A,{X,F,Y}}->
                        H=build(K,third,X,C),
                        emit(D,K,[{title,H}]),
                        emit(D,F,Y);
                    {T,_A,Body}->
                        R=convert(D),
                        emit(D,"ab"++R++"cd",[T,C]),
                        emit(D,"!"++R++"ef",[Body]);
                    _->
                        R=convert(D),
                        lists:append("abc",[C]),
                        emit(D,"!"++R++"ef",[P])
                end.
            build(K,Tag,X,C)->{C,X,Tag,K}.
            convert(Y)->[Y].
            emit(D,K,L)->put(result,{D,K,L}).
            prefix([])->no;
            prefix([$z|Rest])->case Rest of "zab"++_S->yes; _->prefix(Rest) end;
            prefix([_|T])->prefix(T).
            digits([A,B,C|Rest])->
                X=A-49,Y=B-49,Z=C-49,
                {choose(X,Y,Z),Rest}.
            choose(1,2,3)->first;
            choose(1,_,_)->one;
            choose(2,_,_)->two.
            pair([X,Y])->[{keys,{label,X}},trail(Y)].
            trail(Y)->{end_key,Y}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "grouped_data.erl"));
        if (Body("dispatch").Count(i => Opcode(i) == TrimFrame) != 3
            || !Body("dispatch").Any(i => Opcode(i) == SelectValue)
            || Body("dispatch").Count(i => Opcode(i) == BadMatch) != 1
            || !Body("choose").Any(i => Opcode(i) == SelectValue)
            || Body("choose").Count(i => Opcode(i) == ExactEqualTest) != 2
            || Body("digits").TakeWhile(i => Opcode(i) != Allocate).Count(i => Opcode(i) == GcBifTwo) != 3
            || Body("prefix").Any(i => Opcode(i) is Allocate or AllocateHeap)
            || !Body("pair").Any(i => Opcode(i) == TestHeap && Value(Items(i, "Operands").First()) == 10))
        {
            throw new InvalidOperationException(WrongNestedTags);
        }

        string escaped = source.Replace("-export([dispatch/3", "-export([choose/3,dispatch/3", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "grouped_data.erl"));
        foreach (var select in Body("choose").Where(i => Opcode(i) == SelectValue))
        {
            object operand = Items(select, "Operands").First();
            if (operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is int)
            {
                throw new InvalidOperationException(WrongNestedTags);
            }
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongByteAlternatives = "Ordered byte matches and guarded state transitions must preserve their failure paths.";

    private static void VerifyByteAlternatives()
    {
        const string source = """
            -module(arithmetic_test).
            -export([limit/3,adjust/1,pick/1,check/1,probe/1,decision/1,read/3]).
            -record(state,{a,b,c}).
            limit(A,B,C)->V=A*B-C,if V<4->4;true->V end.
            adjust(skip=V)->V;
            adjust(hold=V)->V;
            adjust(X) when is_integer(X)->X+3.
            pick(A) when A=:=never->{A,no};
            pick(A) when is_integer(A),A>=2->{A,yes};
            pick(A) when is_record(A,state)->decision(A).
            decision(V)->{record,V}.
            check(#state{a=A,b=B,c=C})->
                ?MODULE:probe(A) andalso ?MODULE:probe(B) andalso decision(C);
            check(S)->?MODULE:probe(S).
            probe(X)->X.
            read(B,Acc,start) when is_binary(B),byte_size(B)<2->{partial,{B,Acc,start}};
            read(<<X,45,Rest/binary>>,Acc,start)->read(Rest,[45,X|Acc],{X});
            read(<<13,X,32,Rest/binary>>,Acc,{X})->read(Rest,[32,X,13|Acc],last);
            read(<<13,X>>=In,Acc,{X})->{partial,{In,Acc,{X}}};
            read(<<13>>=In,Acc,{_}=State)->{partial,{In,Acc,State}};
            read(<<>>=In,Acc,{_}=State)->{partial,{In,Acc,State}};
            read(<<Byte,Rest/binary>>,Acc,{_}=State)->read(Rest,[Byte|Acc],State);
            read(<<13,10>>,Acc,last)->{ok,lists:reverse([10,13|Acc]),<<>>};
            read(<<13,10,R/binary>>,Acc,last)->{ok,lists:reverse([10,13|Acc]),R};
            read(<<13>>=In,Acc,last)->{partial,{In,Acc,last}};
            read(<<>>=In,Acc,last)->{partial,{In,Acc,last}};
            read(<<Byte,Rest/binary>>,Acc,last)->read(Rest,[Byte|Acc],last).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "arithmetic_test.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        object size = Body("read").First(i => Opcode(i) == GcBifOne);
        object binary = Items(size, "Operands").ElementAt(3);
        if (Property(binary, "TypeIndex") is not int index
            || (byte)Property(types[index], "SizeUnit") != BitSyntaxDefaults.BinaryUnit
            || Body("limit").Count(i => Opcode(i) == GcBifTwo) != 2
            || Body("limit").Any(i => Opcode(i) is Allocate or AllocateHeap)
            || !Body("adjust").Any(i => Opcode(i) == SelectValue)
            || !Body("pick").Any(i => Opcode(i) == IsTaggedTuple)
            || Body("check").Count(i => Opcode(i) == SelectValue) != 2
            || Body("check").Count(i => Opcode(i) == TailExternalCallWithFrame) != 2
            || Body("read").Count(i => Opcode(i) == StartBinaryMatch) != 1
            || !Body("read").Any(i => Opcode(i) == SetBinaryPosition)
            || !Body("read").Any(i => Opcode(i) == GetBinaryPosition))
        {
            throw new InvalidOperationException(WrongByteAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedClosures = "Lifted definitions, frame liveness and delayed construction must preserve evaluation order.";

    private static void VerifyNestedClosures()
    {
        const string source = """
            -module(closure_paths).
            -export([post/1,save/2,store/2,empty/0,fold/1,run/2,child/2,reduce/2,build/2,alternate/2,fetch/1,reverse/1,probe/1,spawn_one/2,echo/1,closed/1,live/1,branch/3]).
            empty()->#{}.
            fold([C|Cs]) when C>=3 andalso C=<8->[C+7|Cs];
            fold(L)->L.
            run(N,S)->fun(X)->case X of
                0->[];
                1->[?MODULE:live(fun()->reduce(N,S-1) end)];
                _->T=?MODULE:live(fun()->reduce(N,S div X) end),?MODULE:child(X,T)
            end end.
            child(X,T)->{X,T}.
            reduce(A,B)->{A,B}.
            live(F)->F().
            build(A,7)->?MODULE:echo([?MODULE:echo(A),?MODULE:empty()]);
            build(A,B)->?MODULE:echo([{a,reduce(child(1,B),reduce(A,B))},{b,child(B,?MODULE:empty())},{c,reduce(A,1)}]).
            alternate(A,B)->fun(X)->fun()->reduce(B,X div A) end end.
            fetch(N)->case binary_to_term(<<131,97,N:8>>) of
                none->none;
                V->case hd(atom_to_list(V)) of
                    90 when N>2->fetch(N-1);
                    90->bad;
                    _->V
                end
            end.
            reverse(X)->lists:reverse(X).
            probe(X)->case ?MODULE:branch(k,X,[]) of
                {ok,K}->Extra=?MODULE:echo(K),{v,K,Extra};
                T->T
            end.
            branch(_,X,_)->X.
            spawn_one(A,B)->V={data,A,B},spawn_link(fun()->echo(V) end).
            echo(V)->V.
            closed(X)->?MODULE:echo(?MODULE:child(?MODULE:child(1,X-2),fun(Y)->echo(Y) end)).
            post(To)->To!{self(),start},save(To,[]).
            save(To,Args)->{To,Args}.
            store(Fd,Data)->try
                V=erlang:iolist_to_iovec(Data),
                save(Fd,[put,V])
            catch error:badarg->{error,badarg} end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "closure_paths.erl"));
        var functions = Items(code, "Functions").Select(item => (string)Property(item, "Name")).ToArray();
        int outer = Array.IndexOf(functions, "-alternate/2-fun-1-");
        if (outer < 0 || functions[outer + 1] != "-alternate/2-fun-0-"
            || !Body("-run/2-fun-2-").Any(i => Opcode(i) == SelectValue)
            || Body("-run/2-fun-1-").Any(i => Opcode(i) is Allocate or AllocateHeap)
            || !Body("closed").Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").Last()) == 1)
            || !Body("post").Any(i => Opcode(i) == AllocateHeap)
            || !Body("store").Any(i => Opcode(i) == InitYRegisters)
            || Body("fold").Count(i => Opcode(i) == IsGreaterOrEqual) != 2
            || !Body("probe").Any(i => Opcode(i) == IsTaggedTuple)
            || !Body("build").Any(i => Opcode(i) == Swap)
            || !Body("build").Any(i => Opcode(i) == TestHeap && Value(Items(i, "Operands").First()) == 15)
            || Body("spawn_one").Count(i => Opcode(i) == TestHeap) != 1
            || !Body("fetch").TakeWhile(i => Opcode(i) != Allocate).Any(i => Opcode(i) == CreateBinary))
        {
            throw new InvalidOperationException(WrongNestedClosures);
        }

        string captured = source.Replace("fun(Y)->echo(Y)", "fun(Y)->echo({Y,X})", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(captured, "closure_paths.erl"));
        if (!Body("closed").Any(i => Opcode(i) is Allocate or AllocateHeap && Value(Items(i, "Operands").First()) > 0))
        {
            throw new InvalidOperationException(WrongNestedClosures);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTupleCaseOrder = "Tuple decisions must preserve the original failure value, call order and exception class.";

    private static void VerifyTupleCaseOrder()
    {
        const string source = """
            -module(tuple_cases).
            -export([fetch/1,retry/1,choose/1,shape/1,identity/1,wrap/1,rows/3,lookup/4,scan/1,leave/1,record/2,split/2,tag/2,update/1,raise_it/1]).
            fetch({A,B}=X) when (A bor B) band bnot 15 =:= 0->tag(X,pair);
            fetch({A,B,C}=X) when (A bor B bor C) band bnot 255 =:= 0->tag(X,triple);
            fetch(X) when is_list(X)->case ?MODULE:retry(X) of {ok,I}->identity(I);_->bad end;
            fetch(X) when is_atom(X)->fetch(atom_to_list(X));
            fetch(_)->bad.
            tag(D,{_,_})->D;
            tag(X,K)->{K,X}.
            retry(X)->{ok,X}.
            choose({q,A,B,C})->
                V=case C of #{key:=yes}->yes;_->no end,
                {q,{kind,V},A,B,C}.
            shape(X)->wrap(X).
            wrap(X)->record(X,[]).
            record(X,Y)->{X,Y}.
            identity(X)->X.
            rows(K,T,D)->?MODULE:leave([]),case ?MODULE:tag(D,{T,K}) of
                []->false;
                [{_,Value,[H|Rest]}]->lookup(H,Value,Rest,T)
            end.
            lookup(X,Y,Z,T)->{X,Y,Z,T}.
            scan([{{mark,{A,B}}=K,V}|T])->
                try lists:map(fun identity/1,V) of
                    R->[{K,R}|scan(T)]
                catch C:E:S->io:format("~w/~w~n",[A,B]),erlang:raise(C,E,S) end;
            scan([])->[].
            leave(V)->V.
            split(I,L)->{Before,[H|After]}=lists:split(I-1,L),[H|Before]++After.
            update(M)->?MODULE:identity(maps:without([x],M)).
            raise_it(F)->try F() catch _:R:S->erlang:raise(error,R,S) end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tuple_cases.erl"));
        if (!Body("fetch").Any(i => Opcode(i) == SelectTupleArity)
            || Body("fetch").Count(i => Opcode(i) == GcBifTwo) != 5
            || !Body("choose").Any(i => Opcode(i) == GetMapElements)
            || !Body("scan").Any(i => Opcode(i) == RawRaise)
            || Body("scan").Any(i => Opcode(i) == BuildStacktrace)
            || Body("raise_it").Any(i => Opcode(i) == RawRaise)
            || !Body("raise_it").Any(i => Opcode(i) == BuildStacktrace)
            || !Body("split").Any(i => Opcode(i) == BadMatch))
        {
            throw new InvalidOperationException(WrongTupleCaseOrder);
        }

        const string forwarding = """
            -module(tuple_forward).
            -export([run/1,again/1,third/1,exported/1]).
            run(X)->wrap(X).
            again(X)->shared(X).
            third(X)->shared(X).
            wrap(X)->loop(X,[]).
            shared(X)->loop(X,[]).
            exported(X)->loop(X,[]).
            loop([A|R],Acc)->loop(R,[A|Acc]);
            loop([],Acc)->lists:reverse(Acc).
            """;
        var directory = Directory.CreateTempSubdirectory("tuple_forward_");
        try
        {
            string path = Path.Combine(directory.FullName, "tuple_forward.erl");
            File.WriteAllText(path, forwarding);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var selected = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var functions = Items(selected, "Functions").Select(item => (string)Property(item, "Name")).ToHashSet();
            if (functions.Contains("wrap") || !functions.Contains("shared") || !functions.Contains("exported")
                || !Items(Code(CodeGeneration.CompileBeamModule(forwarding, "tuple_forward.erl")), "Functions")
                    .Any(item => (string)Property(item, "Name") == "wrap"))
            {
                throw new InvalidOperationException(WrongTupleCaseOrder);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        string changed = source.Replace("erlang:raise(C,E,S)", "erlang:raise(exit,{C,E},S)", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "tuple_cases.erl"));
        if (Body("scan").Any(i => Opcode(i) == RawRaise) || !Body("scan").Any(i => Opcode(i) == BuildStacktrace))
        {
            throw new InvalidOperationException(WrongTupleCaseOrder);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedJoin = "Map projection must retain the fall-through error and only narrow inputs proven at every entry.";

    private static void VerifyGuardedJoin()
    {
        const string source = """
            -module(guard_loops).
            -export([route/2,resolve/2,select/2,compare/2,emit/3,notify/3,start/1,compare_node/2]).
            route(#{data:=D}=E,{A,K,L}) when (A==keep orelse A==halt) andalso (K==first orelse K==same orelse K==missing) andalso is_list(L) -> pick(K,D,L,select(A,E));
            route(E,X)->erlang:error(badarg,[E,X]).
            pick(first,#{ids:=I},L,R)->notify(I,L,R);
            pick(same,#{ids:=I},I,R)->R;
            pick(K,D,_,R)->case maps:is_key(ids,D) of false when K==missing; K==same ->R; _->no end.
            select(keep,V)->V;
            select(halt,_)->halt.
            resolve(#{data:=D}=E,{A,K,L}) when (A==keep orelse A==halt) andalso (K==first orelse K==same orelse K==missing) andalso (L==a orelse L==b)->match(K,D,L,select(A,E));
            resolve(E,X)->erlang:error(badarg,[E,X]).
            match(K,A,B,R)->case ?MODULE:compare(A,B) of eq when K==same; K==missing->R; neq when K==first; K==missing->R; _->no end.
            compare(A,A)->eq;
            compare(_,_)->neq.
            emit(D,L,V)->A=lists:concat(["a",L,".",L,"b"]),B=lists:concat(["b",L,"c"]),notify(D,A,[V]),notify(D,B,[61]).
            notify(A,B,C)->{A,B,C}.
            start(K)->case K of left->io:format(""),spawn_link(fun()->ok end);right->io:format(""),spawn_link(fun()->bad end);off->none end.
            compare_node(#{meta:=#{pid:=P}},V) when node(P)=/=node()->V;
            compare_node(_,_)->skip.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guard_loops.erl"));
        if (Body("pick").Count(item => Opcode(item) == SelectValue) != 2
            || Body("match").Count(item => Opcode(item) == SelectValue) != 3
            || Body("route").Count(item => Opcode(item) == SelectValue) != 2
            || Body("select").All(item => Opcode(item) != SelectValue)
            || Body("compare_node").Count(item => Opcode(item) == GetMapElements) != 2
            || !Body("emit").Any(item => Opcode(item) == TrimFrame))
        {
            throw new InvalidOperationException(WrongGuardedJoin);
        }

        string escaped = source.Replace("route/2,", "route/2,pick/4,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "guard_loops.erl"));
        if (Body("pick").Count(item => Opcode(item) == SelectValue) == 2)
        {
            throw new InvalidOperationException(WrongGuardedJoin);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCursorProof = "Only a proven tuple generator may omit shape tests. Rejected inputs must retain their failure edge.";

    private static void VerifyCursorProof()
    {
        const string source = """
            -module(cursor_cases).
            -export([offset/1,adjust/1,rank/1,probe/1,pack/1,project/1,check/1,open/1]).
            offset(N)->?MODULE:adjust(N+2)-1.
            adjust(N)->N.
            rank(N)->case ?MODULE:probe(4) of V when V=<2->{first,offset(N)};V when V=<5->{second,offset(N)};V when V=<7->third;_->unknown end.
            probe(N)->N.
            pack(L)->[ {probe(3),0} || _ <- L ].
            project(L)->[V || {_,V} <- lists:sort(pairs(L))].
            pairs([H|T])->[{H,H}|pairs(T)];
            pairs([])->[].
            check(N)->decode(offset(N)).
            decode(I)->case binary_to_term(<<131,97,I:8>>) of stop->stop; A->case hd(atom_to_list(A)) of 36 when I>0->decode(I-1);36->stop;_->A end end.
            open(L)->[V || {_,V} <- lists:sort(mixed(L))].
            mixed([H|T])->[{H,H},H|mixed(T)];
            mixed([])->[].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cursor_cases.erl"));
        if (Body("-project/1-lc$^0/1-0-").Any(item => Opcode(item) == TestArity)
            || !Body("-open/1-lc$^0/1-0-").Any(item => Opcode(item) == TestArity)
            || !Body("-pack/1-lc$^0/1-0-").Any(item => Opcode(item) == Swap)
            || Body("rank").Count(item => Opcode(item) == TrimFrame) != 2
            || Body("decode").TakeWhile(item => Opcode(item) != Allocate).All(item => Opcode(item) != CreateBinary)
            || Body("offset").Count(item => Opcode(item) == GcBifTwo) != 2)
        {
            throw new InvalidOperationException(WrongCursorProof);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSavedArguments = "A call argument may reuse its saved slot only after the final read. Keep list shape and arithmetic checks on unproven paths.";

    private static void VerifySavedArguments()
    {
        const string source = """
            -module(guard_cases).
            -export([series/1,emit/1,raw/1,ending/2,report/1,pass/2,flags/1,no_fold/1,read/1]).
            series(T)->C="["++lists:concat([lists:last([test]),"c"])++"] "++emit(T),pass({tag,C},[foo]).
            emit(T)->erlang:atom_to_list(T).
            raw(T)->C="["++lists:concat([lists:last([test]),"c"])++"] "++T,pass({tag,C},[foo]).
            pass(X,Y)->{X,Y}.
            ending(Reason,State)->report([{a,b,3},State|[self(),Reason]]),done.
            report(L)->put(log,L).
            flags(F)->A=F band 2>0,B=F band 8>0,C=F band 16>0,[{one,A},{two,B},{three,C}].
            no_fold(F)->A=F band 2>0,B=F band 8>0,C=F band 16>0,[{one,C},{two,B},{three,A}].
            read([Id,Choice])->P=case os:type() of {win32,_}->emit(Id);O->exit({bad,O}) end,
             Q=case Choice of {a,b,[_]}->V=lists:last([ok]),{a,b,[V]};_->Choice end,
             {ok,{state,P,Q}}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guard_cases.erl"));
        if (!Body("series").Any(item => Opcode(item) == Swap)
            || !Body("series").Any(item => Opcode(item) == TrimFrame)
            || Body("raw").Any(item => Opcode(item) == Swap)
            || !Body("ending").Any(item => Opcode(item) == AllocateHeap)
            || Body("flags").Any(item => Opcode(item) == Allocate)
            || Body("flags").Count(item => Opcode(item) == GcBifTwo) != 3
            || !Body("no_fold").Any(item => Opcode(item) == Allocate)
            || Body("read").Count(item => Opcode(item) == IsNil) != 2)
        {
            throw new InvalidOperationException(WrongSavedArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFoldInputs = "Tuple tests require a complete proof across all callers. Preserve failure paths for escaping functions and unproven values.";

    private static void VerifyFoldInputs()
    {
        const string source = """
            -module(fold_cases).
            -export([wrap/1,check/2,escape/2,direct/2,dispatch/2,apply_all/3,from/2,collect/2,strict/1]).
            wrap(Key)->push(Key,{[],sets:new()}).
            push(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
            check(K,Input)->unchecked(K,Input).
            unchecked(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
            escape(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
            dispatch(Arg,{Tag,_}=Data) when Tag==one->direct(Arg,Data);
            dispatch(Arg,{Tag,_}=Data) when Tag==two->direct(Arg,Data);
            dispatch(_,Bad)->{error,{unrecognized,Bad}}.
            direct(A,B)->{B,A}.
            apply_all({call,M},A,L)->[M:from(E,A)||E<-L].
            from(X,Y)->{X,Y}.
            collect(M,L)->[M:from(E,E)||E<-L].
            strict(L)->[{A,B}||{item,A,B}<:-L].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "fold_cases.erl"));
        if (Body("push").Any(item => Opcode(item) == TestArity)
            || !Body("unchecked").Any(item => Opcode(item) == TestArity)
            || !Body("escape").Any(item => Opcode(item) == TestArity)
            || !Body("dispatch").Any(item => Opcode(item) == SelectValue)
            || !Body("apply_all").Any(item => Opcode(item) == DynamicApply)
            || !Body("-strict/1-lc$^0/1-0-").Any(item => Opcode(item) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongFoldInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDefinitionOrder = "Emit local helpers in reverse Core order and keep the inline failure behind lifted definitions.";

    private static void VerifyMixedDefinitions()
    {
        const string source = """
            -module(mixed_rows).
            -export([batch/1,project/1,wrap/1]).
            batch(L)->{ok,route(L)}.
            route([{node,N,I,J,V}|R])->Z=scan(V),[{node,N,I,J,Z}|route(R)];
            route([])->[].
            scan([{record,B}|Xs])->collect(B,Xs,[]);
            scan([X|Xs])->[X|scan(Xs)];
            scan([])->[].
            collect([{emit,[X],Args,{f,M,A,I}}|Ys],Xs,Acc)->chunk(Acc)++[{f,M,A,I,X,{items,Args}}|collect(Ys,Xs,[])];
            collect([X|Ys],Xs,Acc)->collect(Ys,Xs,[X|Acc]);
            collect([],Xs,Acc)->chunk(Acc)++scan(Xs).
            chunk([_|_]=Acc)->[{group,lists:reverse(Acc)}];
            chunk([])->[].
            project(Xs)->[N || {row,N} <- Xs].
            wrap(L)->lists:map(fun(X)->{X,X} end,L).
            """;
        var directory = Directory.CreateTempSubdirectory("mixed_rows_");
        try
        {
            string path = Path.Combine(directory.FullName, "mixed_rows.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline), Term.Tuple(Term.A(CompilerOptionNames.InlineSize), Term.I(40))]
            );
            var image = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var names = Items(image, "Functions").Select(item => (string)Property(item, "Name")).ToArray();
            if (names is not [.., "-wrap/1-anonymous-0-", "-project/1-lc$^0/1-0-", "-inlined-scan/1-"]
                || Items(Code(CodeGeneration.CompileBeamModule(source, "mixed_rows.erl")), "Functions")
                    .Any(item => (string)Property(item, "Name") == "-inlined-scan/1-"))
            {
                throw new InvalidOperationException(WrongDefinitionOrder);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongBranchProof = "Shared predicate tails and list projections require disjoint keys, a closed selector and proven input shapes.";

    private static void VerifyBranchProofs()
    {
        const string source = """
            -module(branch_cases).
            -export([check/2,order/2,format/3,closed/2,read/1,open/1,prepare/1,walk/2,walk_unknown/2,one/1]).
            -record(slot,{port,callback,flag}).
            check(a,V) when V==true; V==false -> true;
            check(b,V) -> io_lib:printable_list(V);
            check(c,{K,L}) when is_atom(K),is_list(L) -> true;
            check(d,V) -> io_lib:printable_list(V);
            check(_,_) -> false.
            order(a,V) when V==true; V==other -> true;
            order(c,{K,L}) when is_atom(L),is_list(K) -> true;
            order(_,_) -> false.
            closed(A,B) -> {make(first,A,B),make(second,A,B)}.
            make(M,A,B) -> P=lists:last(["pre"]), S=case M of first->"x";second->"y" end,P++"/"++S++A++" "++B.
            format(M,A,B) -> P=lists:last(["pre"]), S=case M of first->"x";second->"y" end,P++"/"++S++A++" "++B.
            read(X) -> update(#slot{flag=X}).
            update(S) -> P=lists:last([key]), C=case lists:last([{one,two,old}]) of
             {one,two,_}->T=lists:last([value]),{one,two,[T]}; V->V end,
             {on,S#slot{port=P,callback=C}}.
            open(S) -> P=lists:last([key]), C=case lists:last([{one,two,old}]) of
             {one,two,_}->T=lists:last([value]),{one,two,[T]}; V->V end,
             {on,S#slot{port=P,callback=C}}.
            one(L)->[V||[V]<-walk(L,[])].
            prepare(T) -> case T of {ok,X}->X; {fail,E}->exit(E) end.
            walk([],R)->R;
            walk([X|Xs],R)->case lists:member(X,Xs) of true->walk(Xs,R);false->walk(Xs,[X|R]) end.
            walk_unknown(L,R)->[X||X<-walk(L,R)].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "branch_cases.erl"));
        if (Body("check").Count(item => Opcode(item) == TailExternalCall) != 1
            || Body("check").Count(item => Opcode(item) == BifOne) != 2
            || Body("order").Any(item => Opcode(item) == BifOne)
            || Body("make").Any(item => Opcode(item) == CaseEnd)
            || !Body("format").Any(item => Opcode(item) == CaseEnd)
            || Body("update").Any(item => Opcode(item) == BadRecord)
            || !Body("open").Any(item => Opcode(item) == BadRecord)
            || Body("-one/1-lc$^0/1-0-").Count(item => Opcode(item) == IsNil) != 1
            || Body("-one/1-lc$^0/1-0-").Any(item => Opcode(item) == TailExternalCall)
            || !Body("-walk_unknown/2-lc$^0/1-0-").Any(item => Opcode(item) == TailExternalCall)
            || !Body("walk").Any(item => Opcode(item) == IsNil))
        {
            throw new InvalidOperationException(WrongBranchProof);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReachability = "Drop only the recursive helper behind a proven false input. Keep unknown inputs and escaping functions.";

    private static void VerifyForwardedFlags()
    {
        const string source = """
            -module(folded_flags).
            -export([run/1,open/1,escape/0,known/1]).
            flag() -> true =:= false.
            run(X) -> pass(flag() andalso X).
            pass(B) -> split(B).
            split(true) -> down(3);
            split(_) -> done().
            down(0) -> zero;
            down(N) -> down(N-1).
            done() -> default.
            open(X) -> other(X).
            other(true) -> up(3);
            other(_) -> done().
            up(0) -> full;
            up(N) -> up(N-1).
            known(X) -> send_to(flag() andalso X).
            send_to(B) -> branch(B).
            branch(true) -> keep(2);
            branch(_) -> done().
            keep(0) -> kept;
            keep(N) -> keep(N-1).
            escape() -> fun branch/1.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "folded_flags.erl"));
        var names = Items(code, "Functions").Select(item => (string)Property(item, "Name")).ToHashSet(StringComparer.Ordinal);
        if (names.Contains("down") || !names.Contains("up") || !names.Contains("keep") || !names.Contains("branch"))
        {
            throw new InvalidOperationException(WrongReachability);
        }
    }

    private const string WrongObservedReplies = "Retain mailbox order, guard rejection and timeout edges across the saved call frame.";

    private static void VerifyObservedReplies()
    {
        const string source = """
            -module(reply_cases).
            -export([observe/2,invoke/2,probe/1,send_to/2,track/2,find/2,open/2,cycle/4]).
            observe(N,A)->
             case probe(N) of
              down->offline;
              up->track(N,true), send_to({box,N},{ask,self(),A}),
                  receive
                   {lost,N}->gone;
                   {ok,X}->track(N,false),X
                  end
             end.
            probe(X)->X.
            send_to(D,M)->put(address,{D,M}).
            track(N,B)->put(N,B).
            find([],_) -> empty;
            find([H|T],K) -> case invoke(H,K) of miss -> find(T,K); R -> R end.
            invoke(H,H)->hit;
            invoke(_,_) -> miss.
            open(N,A)->
             case probe(N) of
              down->offline;
              up->track(N,true), send_to({box,N},{ask,self(),A}),
                  receive
                   {lost,N}->gone;
                   {ok,X} when is_integer(X)->track(N,false),X
                  after 0->timeout end
             end.
            cycle(N,Path,Meta,S)->
             I=N+1,
             case take(Path++[I],Path,S) of
              {done,{fail,R},S1}->reject(unit,Path,Meta,R,S1);
              {done,V,S1}->accept(unit,Path,Meta,V,S1);
              S1->cycle(I,Path,Meta,S1)
             end.
            take(_,_,skip)->go;
            take(X,_,S)->{done,S,X}.
            reject(K,P,M,R,S)->{reject,K,P,M,R,S}.
            accept(K,P,M,V,S)->{accept,K,P,M,V,S}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "reply_cases.erl"));
        if (Body("observe").Count(item => Opcode(item) == RemoveMessage) != 2
            || !Body("observe").Any(item => Opcode(item) == Swap)
            || !Body("observe").Any(item => Opcode(item) == Wait)
            || !Body("observe").Any(item => Opcode(item) == TrimFrame)
            || Body("observe").Any(item => Opcode(item) == ReceiveTimeout)
            || !Body("open").Any(item => Opcode(item) == ReceiveTimeout)
            || !Body("find").Any(item => Opcode(item) == GetList)
            || !Body("find").Any(item => Opcode(item) == TailLocalCallWithFrame)
            || !Body("cycle").Any(item => Opcode(item) == AllocateHeap)
            || Value(Items(Body("cycle").First(item => Opcode(item) == Move), "Operands").First()) != 0)
        {
            throw new InvalidOperationException(WrongObservedReplies);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPredicateClosures = "Only a proven boolean predicate can bypass the badarg path. Retain both rejecting selector edges.";

    private static void VerifyPredicateClosures()
    {
        const string source = """
            -module(predicate_cases).
            -compile(inline).
            -export([scan/2,check/2,choose/4,open/4,pick/2,run/2]).
            scan(K,L) -> lists:any(fun({pair,A,B})->check(K,A) orelse check(K,B) end,L).
            check(X,X)->true;
            check(_,_) ->false.
            run(K,L)->lists:any(fun({pair,A,B})->pick(K,A) orelse pick(K,B) end,L).
            pick(_,X)->X.
            choose(T,H,none,R)->
             case proplists:get_value(mode,T,first) of
              first->io_lib:format("~p ~p",[R,H]);
              second->io_lib:format("~w ~w",[R,H])
             end;
            choose(T,H,U,R)->
             case proplists:get_value(mode,T,first) of
              first->io_lib:format("~p ~p ~p",[R,U,H]);
              second->io_lib:format("~w ~w ~w",[R,U,H])
             end.
            open(T,H,U,R)->
             case proplists:get_value(mode,T,first) of
              first when U=:=H->io_lib:format("~p ~p",[R,H]);
              second->io_lib:format("~w ~w",[R,H])
             end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "predicate_cases.erl"));
        if (!Body("-scan/2-anonymous-1-").Any(item => Opcode(item) == TailLocalCallWithFrame)
            || Body("-run/2-anonymous-1-").Any(item => Opcode(item) == TailLocalCallWithFrame)
            || Body("choose").Count(item => Opcode(item) == CaseEnd) != 2
            || !Body("open").Any(item => Opcode(item) == CaseEnd))
        {
            throw new InvalidOperationException(WrongPredicateClosures);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPackedCalls = "Keep local node calls distinct from BIFs and construct the argument list before dispatch.";

    private static void VerifyPackedCalls()
    {
        const string source = """
            -module(packed_calls).
            -compile({no_auto_import,[node/0]}).
            -export([pass/3,local/3,check/2,tag/1,run/1]).
            pass(A,B,C) -> L=[self(),A,B,C], dispatch(one,two,L).
            local(A,B,C) -> L=[node(),A,B,C], dispatch(one,two,L).
            node() -> tag.
            dispatch(K,V,L) -> {K,V,L}.
            check(low,N) -> 3 =< N;
            check(high,N) -> 8 > N;
            check(middle,N) -> 5 =< N.
            tag([]) -> K=first,{K,1};
            tag(on) -> K=second,{K,2}.
            run(L) -> F=fun(X)->{item,X} end, lists:map(F,L).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "packed_calls.erl"));
        if (!Body("pass").Any(item => Opcode(item) == BifZero)
            || Body("pass").Any(item => Opcode(item) == Allocate)
            || Body("local").Any(item => Opcode(item) == BifZero)
            || !Body("local").Any(item => Opcode(item) == TailLocalCallWithFrame)
            || Body("check").Count(item => Opcode(item) == BifTwo) != 3
            || Body("run").Any(item => Opcode(item) == AllocateHeap)
            || !Body("tag").Any(item => Opcode(item) == IsNil))
        {
            throw new InvalidOperationException(WrongPackedCalls);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTraversal = "Guard dominance requires matching bounds and a numeric selector requires every caller to be known.";

    private static void VerifyTraversal()
    {
        const string source = """
            -module(lookup_cases).
            -export([list/1,other/1,identity/1,decode/1,closed/1,open/1,escape/0]).
            list(L)->lists:sort([{K,decode(if N =< 4->N;true->N-4 end)}
                          || {{key,K},N} <- identity(L), is_atom(K) andalso K =/= hidden, not (N =< 4)]).
            other(L)->lists:sort([{K,decode(if N =< 6->N;true->N-4 end)}
                          || {{key,K},N} <- identity(L), is_atom(K) andalso K =/= hidden, not (N =< 4)]).
            identity(L)->L.
            decode(N)->N.
            closed(X)->rank(X-1).
            rank(1)->a;
            rank(2)->b;
            rank(3)->c.
            open(X)->escaped(X-1).
            escaped(1)->a;
            escaped(2)->b;
            escaped(3)->c.
            escape()->fun escaped/1.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "lookup_cases.erl"));
        if (!Body("-list/1-lc$^0/1-0-").Any(item => Opcode(item) == Swap)
            || !Body("other").Any(item => Opcode(item) == IsGreaterOrEqual)
            || !IsTyped("rank") || IsTyped("escaped"))
        {
            throw new InvalidOperationException(WrongTraversal);
        }

        bool IsTyped(string name)
        {
            object selector = Body(name).Single(item => Opcode(item) == SelectValue);
            object input = Items(selector, "Operands").First();

            return input.GetType().GetProperty("TypeIndex")!.GetValue(input) is int;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDefaultLocations = "Use construction lines for omitted fields and preserve explicit and wildcard call locations.";

    private static void VerifyDefaultLocations()
    {
        const string source = """
            -module(record_site).
            -export([first/0,second/0,explicit/0,wild/0,wrap/1,strict/1,pair/2,checked/1]).
            -record(box,{key=os:type(),value={tag,os:type()}}).
            first() ->
             #box{}.
            second() ->
             #box{}.
            explicit() ->
             #box{key=
              os:type(),value=manual}.
            wild() ->
             #box{_=
              os:type()}.
            wrap(X) -> try _=strict(X), true catch _:_ -> false end.
            strict(ok)->ok.
            pair(A,B) -> try map(strict(A),strict(B)) catch _:_ -> error(badarg,[A,B]) end.
            map(A,B)->{A,B}.
            checked([])->true;
            checked([X])->true=(is_integer(X) andalso X>0);
            checked([X|Xs])->true=(is_integer(X) andalso X>=0),checked(Xs).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_site.erl"));
        var locations = ((IEnumerable)Property(code, "SourceLocations")).Cast<Term>().ToArray();
        if (!CallsAt("first", 5) || !CallsAt("second", 7) || !CallsAt("explicit", 10)
            || !CallsAt("wild", 13) || !Body("pair").Any(item => Opcode(item) == TryCase)
            || Body("checked").Count(item => Opcode(item) == BadMatch) != 2)
        {
            throw new InvalidOperationException(WrongDefaultLocations);
        }

        bool CallsAt(string name, int expected)
        {
            var lines = Body(name).Where(item => Opcode(item) == Line)
                .Select(item => locations[(int)Value(Items(item, "Operands").Single())]).ToArray();

            return lines.Any(item => item is Cons { Tail: Cons { Head: TupleTerm { Items: [_, Integer number] } } }
                    && number.Value == expected)
                && !lines.Any(item => item is Cons { Tail: Cons { Head: TupleTerm { Items: [_, Integer number] } } }
                    && number.Value == 3);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDeferredRead = "Keep projected fields before nested tuple guards and track the input binary unit independently from its match context.";

    private static void VerifyDeferredRead()
    {
        const string filter = """
            -module(projected_filter).
            -export([members/2]).
            fields({A,B,C}) -> {A,B,C}.
            members(Source, Key) ->
                {A,B,C} = fields(Source),
                case invoke(fun() -> read({Key,A,B,C}) end) of
                    {failed, Why} -> {error, Why};
                    {ready, Rows} ->
                        {ok, [V || {item,{K,X,Y,Z},V} <- Rows,
                                   K == Key, X == A, Y == B, Z == C]}
                end.
            invoke(F) -> F().
            read(Key) -> {ready,[{item,Key,yes},{item,{other,a,b,c},no},bad]}.
            """;
        const string slice = """
            -module(binary_unit_site).
            -export([take/1]).
            -record(span, {width, bytes, marker}).

            take(#span{bytes = Bin} = State) when is_binary(Bin) ->
                N = State#span.width,
                if
                    byte_size(Bin) >= N ->
                        <<Head:N/binary, Tail/binary>> = Bin,
                        Next = State#span{bytes = Tail},
                        {chunk, Head, Next};
                    byte_size(Bin) < N ->
                        {end_of_input, Bin, State#span.marker}
                end;
            take(Old) ->
                Upgraded = convert(Old),
                take(Upgraded).

            convert({old, Bytes, N}) ->
                #span{width = N, bytes = Bytes, marker = converted}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(filter, "projected_filter.erl"));
        var fn = Items(code, "Functions").Single(item => ((string)Property(item, "Name")).Contains("-lc$", StringComparison.Ordinal));
        int start = (int)Property(fn, "FirstInstructionIndex");
        int end = (int)Property(fn, "EndInstructionIndex");
        var opcodes = Items(code, "Instructions").Skip(start).Take(end - start).Select(Opcode).ToArray();
        byte[] image = CodeGeneration.CompileBeamModule(slice, "binary_unit_site.erl");
        var types = BeamDocumentationEmissionChecks.Chunks(image).Single(chunk => chunk.Id == "Type").Data;
        int guard = Array.IndexOf(opcodes, IsTuple);
        if (guard < 2 || opcodes[guard - 1] != GetTupleElement || opcodes[guard - 2] != GetTupleElement
            || !types.AsSpan(10).StartsWith(new byte[] { 0x80, 0x02, 0x07 })
            || !types.AsSpan(31).StartsWith(new byte[] { 0x00, 0x02 }))
        {
            throw new InvalidOperationException(WrongDeferredRead);
        }
    }

    private const string WrongCursor = "Respect escaped list tails, discarded UTF validation, closure labels and independent catch bindings.";

    private static void VerifyCursorProofs()
    {
        const string source = """
            -module(guard_site).
            -export([safe/1,bound/2,read/1,open/1,go/1,span/1,utf/1,clean/1,pack/3,format/1]).
            safe(X) -> try inner(X) of {ok,E} -> E catch throw:E -> E end.
            inner(X) -> throw(X).
            bound(E,X) -> try other(X) of {ok,E} -> E catch throw:E -> E end.
            other(X) -> throw(X).
            read(L) -> sizes([X || X <- L]).
            sizes([A,B]=S) when A>=1,B>=0 -> S;
            sizes([A,B,C]=S) when A>=1,B>=0,C>0 -> S;
            sizes([A,B,C|[_|_]=R]=S) when A>=1,B>=0,C>=0 -> check(R), S.
            check([])->ok;
            check([0])->error(trailing);
            check([N|Ns]) when N>=0 -> check(Ns).
            open([A,B]=S) when A>=1,B>=0 -> S;
            open([A,B,C]=S) when A>=1,B>=0,C>0 -> S;
            open([A,B,C|[_|_]=R]=S) when A>=1,B>=0,C>=0 -> outside(R), S.
            outside(R) -> is_list(R).
            go(T) -> F=fun(N) -> parts(N) end, render(T,F).
            render({_,_,C}=T,F) when is_tuple(T) andalso is_function(F) ->
                {A,B}=F(T), join(A,B,C).
            parts({A,B,_}) -> {B,A}.
            join(A,B,C) -> {A,B,C}.
            span(X) -> 5 =< X andalso X =< 11.
            utf(S) ->
                B=clean(S),
                case B of <<97/utf8,_/utf8,_/binary>> -> error(prefix); _ -> ok end,
                {I,R}=pair(B),
                true=empty(R), I.
            clean(X)->X.
            pair(X)->{X,[]}.
            empty([])->true.
            pack(Data,From,To) ->
                Flag=get(enabled),
                Limit=case To of latin1->255; _->16#10ffff end,
                case catch unicode:characters_to_list(Data,From) of
                    L when is_list(L) ->
                        unicode:characters_to_binary(
                            [case X of
                                10 when Flag -> [13,10];
                                High when High>Limit -> ["\\x{",erlang:integer_to_list(X,16),125];
                                Low -> Low
                             end || X <- L],unicode,To);
                    _ -> error
                end.
            format({L,lists,L})->io_lib:format("~w",[L]);
            format({_,M,V})->M:reverse(V);
            format(V)->erlang:atom_to_list(V).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guard_site.erl"));
        if (!Body("utf").Any(item => Opcode(item) == SkipBinaryUtf8)
            || !Body("sizes").TakeWhile(item => Opcode(item) != Allocate).Any(item => Opcode(item) == GetList)
            || !Body("open").Any(item => Opcode(item) == IsNil)
            || !Body("render").Any(item => Opcode(item) == LocalCall)
            || Body("format").Count(item => Opcode(item) == ExactEqualTest) < 2
            || TailArity("inner") != 3 || TailArity("other") != 1)
        {
            throw new InvalidOperationException(WrongCursor);
        }

        int TailArity(string name) =>
            (int)Value(Items(Body(name).Single(item => Opcode(item) == TailExternalCall), "Operands").First());

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClosureGenerator = "Keep tuple tests for unknown elements and lower each closed generator in its own fun scope.";

    private static void VerifyClosureStreams()
    {
        const string source = """
            -module(closure_site).
            -export([delayed/1, loose/1, bad/1, merge/2, walk/2, report/3, lower/2]).
            delayed(B) -> fun(N) -> Rows=collect(N,B,[]), [take(K) || {K,_} <- Rows] end.
            collect(0,_,A) -> lists:reverse(A);
            collect(N,B,A) -> collect(N-1,B,[pair(B,N)|A]).
            pair(B,N) -> {N,B}.
            take(N) -> N+1.
            loose(B) -> fun(N) -> Rows=untyped(N,B,[]), [take(K) || {K,_} <- Rows] end.
            untyped(0,_,A) -> lists:reverse(A);
            untyped(N,B,A) -> untyped(N-1,B,[B|A]).
            bad(B) -> fun(_) -> [take(K) || {K,_} <- B] end.
            merge({P,K},[]) -> [{P,K}];
            merge({P,K},[{Q,V}|T]) when P < Q -> [{P,K},{Q,V}|T];
            merge(E,[H|T]) -> [H|merge(E,T)].
            walk(_,[]) -> done;
            walk(C,[{K,V}|T]) -> notify(C,K,V), walk(C,T).
            notify(C,K,V) -> put(C,{K,V}).
            report(A,B,L) -> [{K,combine(V,A,B)} || {K,V} <- L].
            combine(V,A,B) -> {V,A,B}.
            lower(one,A) -> C=10, pair(C,A);
            lower(two,A) -> C=20, pair(C,A).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "closure_site.erl"));
        if (Body("-delayed/1-lc$^0/1-0-").Any(item => Opcode(item) == IsNil)
            || !Body("-delayed/1-lc$^0/1-0-").Any(item => Opcode(item) == Swap)
            || !Body("-loose/1-lc$^0/1-0-").Any(item => Opcode(item) == IsNil)
            || !Body("-bad/1-lc$^0/1-0-").Any(item => Opcode(item) == IsNil)
            || !Body("-report/3-lc$^0/1-0-").Any(item => Opcode(item) == TrimFrame)
            || !Body("walk").Any(item => Opcode(item) == GetList)
            || !Body("merge").Any(item => Opcode(item) == GetList))
        {
            throw new InvalidOperationException(WrongClosureGenerator);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private static object ReadExportReferences(byte[] image)
    {
        var options = new EtfDecodeOptions
        {
            ExternalFunctionFactory = (identity, _) => new FunctionTerm(identity, (_, arguments) => ValueTask.FromResult(arguments[0]))
        };
        var structure = BeamBinaryHostAccess.Call(
            BeamBinaryHostAccess.Type("BeamStructureReader"),
            "Read",
            new ReadOnlyMemory<byte>(image),
            options
        );

        return BeamBinaryHostAccess.Call(BeamBinaryHostAccess.Type("BeamLinkedCodeReader"), "Read", structure);
    }

    private const string WrongProductProof = "Use typed fun calls only when every incoming callback has the expected arity.";

    private static void VerifyProductCallers()
    {
        const string source = """
            -module(product_site).
            -export([closed/1,open/2]).
            closed(X) ->
                Options=maps:merge(#{rows=>[a,b],zcols=>[c,d],lo=>2,hi=>4},X),
                Token=make_ref(),
                run(Options,3,Token,fun erlang:tuple_size/1).
            run(#{rows:=R,zcols:=C,lo:=Lo,hi:=Hi},P,T,F)
                  when is_list(R),is_list(C), Lo>=1,Lo=<(1 bsl 8),Hi>=1,Hi=<20 ->
                Count=lists:sum([F({A,B,Hi,Lo,P,T}) || B <- C, A <- R]),
                {Lo,Count};
            run(_,_,_,_) -> error(badarg).
            open(X,F) ->
                Options=maps:merge(#{rows=>[a,b],zcols=>[c,d],lo=>2,hi=>4},X),
                Token=make_ref(),
                unknown(Options,3,Token,F).
            unknown(#{rows:=R,zcols:=C,lo:=Lo,hi:=Hi},P,T,F)
                  when is_list(R),is_list(C), Lo>=1,Lo=<(1 bsl 8),Hi>=1,Hi=<20 ->
                Count=lists:sum([F({A,B,Hi,Lo,P,T}) || B <- C, A <- R]),
                {Lo,Count};
            unknown(_,_,_,_) -> error(badarg).
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "product_site.erl"));
        if (!Body("-run/4-lc$^1/1-1-").Any(item => Opcode(item) == CallFunTyped)
            || !Body("unknown").Any(item => Opcode(item) == CallFun)
            || Body("unknown").Any(item => Opcode(item) == CallFunTyped)
            || Body("run").Any(item => Opcode(item) == IsMap))
        {
            throw new InvalidOperationException(WrongProductProof);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFoldProjection = "Preserve both uses of the accumulator after a map fold.";

    private static void VerifyFoldProjection()
    {
        const string source = """
            -module(fold_site).
            -compile(inline).
            -export([pass/2]).
            pass(Items,Tag) ->
                Wrapped=lists:map(fun({A,B}) -> {A,B} end,Items),
                {Rows,Acc}=lists:mapfoldl(fun({K,V},Prev) -> {{K,V},[{Tag,K}|Prev]} end,[],Wrapped),
                Once=[tag(X,Acc) || X <- Acc],
                Twice=[tag(X,Once) || X <- Rows],
                [K || {K,_} <:- Twice].
            tag(X,L) -> {X,L}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "fold_site.erl"));
        if (!Body("pass").Any(item => Opcode(item) == TrimFrame)
            || Body("pass").Count(item => Opcode(item) == GetTupleElement) != 2)
        {
            throw new InvalidOperationException(WrongFoldProjection);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCursorDispatch = "Only specialize closed integer cursors and tuple inputs with proven incoming edges.";

    private static void VerifyCursorDispatch()
    {
        const string source = """
            -module(cursor_site).
            -export([scan/1,open/3,drop/0,measure/1,peek/1,keep/1,retry/1]).
            scan(X) -> advance(X,1,0).
            advance([1|T],N,C) -> advance(T,N+1,C);
            advance([2,1|T],N,_C) -> advance(T,N+1,0);
            advance([2|T],N,_C) -> advance(T,N+1,0);
            advance([3|T],N,C) -> advance(T,N,bump(C));
            advance([4,_|T],N,C) -> advance(T,N,C+2);
            advance([_|T],N,C) -> advance(T,N,C+1);
            advance([],_,C) -> C.
            bump(C) -> C-(C rem 4)+4.
            open([1|T],N,C) -> open(T,N+1,C);
            open([2|T],N,_C) -> open(T,N+1,0);
            open([_|T],N,C) -> open(T,N,C+1);
            open([],_,C) -> C.
            drop() ->
                case get(active) of false -> done; _ ->
                    case get(saved) of [_|T] -> put(saved,T); [] -> done end
                end.
            measure({Key,Value,Tail}) ->
                if Value > 0 -> [{key,atom_to_list(Key)++"!"},{size,Value}|Tail];
                   true -> Tail end;
            measure(_) -> [].
            peek([H|T]) when is_integer(H), H > 0 -> [H|peek(T)];
            peek([]) -> [];
            peek(X) -> erlang:display({bad,X}),exit(bad).
            keep([H|T]) when is_integer(H), H > 0 -> [H|keep(T)];
            keep([]) -> [];
            keep(X) -> {bad,X}.
            retry({A,B,C}) -> {A,B,keep(C)};
            retry({A,B}) -> {A,keep(B)}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cursor_site.erl"));
        if (!Body("advance").Any(i => Opcode(i) == SelectValue)
            || !Body("advance").Any(i => Opcode(i) == GetTail)
            || Body("open").Any(i => Opcode(i) == SelectValue)
            || !Body("retry").Any(i => Opcode(i) == IsTuple)
            || !Body("drop").Any(i => Opcode(i) == GetTail)
            || !Body("measure").Any(i => Opcode(i) == GetTupleElement)
            || !Body("peek").Any(i => Opcode(i) == IsNil)
            || !Body("keep").Any(i => Opcode(i) == IsNil))
        {
            throw new InvalidOperationException(WrongCursorDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNativeEntry = "Implicit NIF entries must cover only top-level definitions after their frame setup.";

    private static void VerifyNativeEntries()
    {
        const string source = """
            -module(native_entries).
            -export([init/1, transform/1, apply/1, empty/0, trap/1, spawn_fun/0]).
            init(Arg) -> erlang:load_nif("not-a-library",Arg).
            transform(A) -> {m,A}.
            apply(A) -> X=probe:foo(A),probe:bar(X).
            empty() -> ok.
            trap(A) -> try probe:foo(A) catch _:_->A end.
            spawn_fun() -> fun(X)->X end.
            """;
        const string local = """
            -module(local_entries).
            -export([test/1,load_nif/2]).
            load_nif(X,Y) -> {X,Y}.
            test(Arg) -> load_nif(local,Arg).
            """;
        const string fileName = "native_entries.erl";
        object code = Code(CodeGeneration.CompileBeamModule(source, fileName));
        string explicitEmpty = source.Replace("-export", "-nifs([]).\n-export", StringComparison.Ordinal);
        if (CountEntries(code) != 8
            || Body("-spawn_fun/0-fun-0-").Any(i => Opcode(i) == NifStart)
            || !AfterSetup("transform", TestHeap)
            || !AfterSetup("apply", Allocate)
            || !AfterSetup("trap", Move)
            || CountEntries(Code(CodeGeneration.CompileBeamModule(explicitEmpty, fileName))) != 0
            || CountEntries(Code(CodeGeneration.CompileBeamModule(local, "local_entries.erl"))) != 0)
        {
            throw new InvalidOperationException(WrongNativeEntry);
        }

        static int CountEntries(object image) => Items(image, "Instructions").Count(i => Opcode(i) == NifStart);

        bool AfterSetup(string name, int previous)
        {
            var body = Body(name);
            int index = Array.FindIndex(body, item => Opcode(item) == NifStart);

            return index > 0 && Opcode(body[index - 1]) == previous;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongResultCopies = "Forward the joined argument and keep the next result in X0 across independent copies.";

    private static void VerifyResultCopies()
    {
        const string source = """
            -module(result_edges).
            -export([resolve/2]).
            resolve(Key, Flag) ->
                {yes, Path} = dep:lookup(a),
                Base = case dep:test(Path) of
                    true ->
                        Part = dep:combine([first,second]),
                        dep:combine(strip(Path,Part),suffix);
                    false -> dep:base(root)
                end,
                Name = case dep:kind() of
                    {local,_} -> Key ++ "a";
                    _ -> Key ++ "b"
                end,
                case dep:probe(dep:combine(Base,Name)) of
                    {ok,_} -> {Base,Base};
                    {error,_} ->
                        Part2 = case dep:kind() of
                            {local,_} -> local;
                            _ -> dep:platform(other)
                        end,
                        Alt = dep:combine(Base,Part2),
                        case dep:probe(dep:combine(Alt,Name)) of
                            {ok,_} -> {Base,Alt};
                            {error,_} ->
                                dep:log(Flag,failed,[Name,Base]),
                                erlang:error(missing)
                        end
                end.
            strip(S,S) -> [];
            strip([H|T],S) -> [H|strip(T,S)].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "result_edges.erl"));
        var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "resolve");
        int first = (int)Property(fn, "FirstInstructionIndex");
        int end = (int)Property(fn, "EndInstructionIndex");
        var body = Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        if (body.Count(item => Opcode(item) == Move) != 28
            || body.Count(item => Opcode(item) == InitYRegisters) != 5)
        {
            throw new InvalidOperationException(WrongResultCopies);
        }
    }

    private const string WrongReceiverSetup = "Retain live binary inputs, reserve closure heap and guard an unproved list tail.";

    private static void VerifyReceiverSetup()
    {
        const string source = """
            -module(receiver_site).
            -export([second/1,third/1,unsafe/1,twice/1,combine/5, fold/1, open/3]).
            second([A,B,C,D,E,F]) -> combine(B,<<A/binary,C/binary>>,D,E,F).
            third([A,B,C,D,E,F]) -> combine(B,C,<<D/binary,A/binary>>,E,F).
            unsafe([A,B,C,D,E,F]) -> combine(B,C,D,<<E/binary,A/binary>>,F).
            twice([A,B,C,D,E,F]) -> combine(B,<<A/binary,A/binary>>,D,E,{C,F}).
            combine(A,B,C,D,E) -> {A,B,C,D,E}.
            fold(Map) -> loop(Map,[foo,bar],initial()).
            initial() -> #{foo => #{},bar => #{}}.
            loop(_,[],S) -> S;
            loop(Input,[K|Ks],Acc) ->
                P=maps:filtermap(fun(A,B) -> {true,{A,B}} end,maps:get(K,Input,#{})),
                Next=Acc#{K=>maps:merge(maps:get(K,Acc),P)},
                loop(Input,Ks,Next).
            open(_,[],S) -> S;
            open(Input,[K|Ks],Acc) ->
                P=maps:filtermap(fun(A,B) -> {true,{A,B}} end,maps:get(K,Input,#{})),
                Next=Acc#{K=>maps:merge(maps:get(K,Acc),P)},
                open(Input,Ks,Next).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "receiver_site.erl"));
        if (!Body("second").Any(item => Opcode(item) == CreateBinary)
            || !Body("third").Any(item => Opcode(item) == CreateBinary)
            || Body("second").Any(item => Opcode(item) == Allocate)
            || Body("third").Any(item => Opcode(item) == Allocate)
            || !Body("unsafe").Any(item => Opcode(item) == Swap)
            || Body("twice").Any(item => Opcode(item) == Allocate || Opcode(item) == TestHeap)
            || !Body("twice").Any(item => Opcode(item) == CreateBinary && Value(Items(item, "Operands").ElementAt(1)) == 3)
            || !HasClosureHeap("loop") || !HasClosureHeap("open")
            || Body("loop").Any(item => Opcode(item) == IsNil)
            || !Body("open").Any(item => Opcode(item) == IsNil))
        {
            throw new InvalidOperationException(WrongReceiverSetup);
        }

        bool HasClosureHeap(string name)
        {
            var body = Body(name);
            int index = Array.FindIndex(body, item => Opcode(item) == MakeFun);

            return index >= 2 && Opcode(body[index - 1]) == GetList && Opcode(body[index - 2]) == TestHeap;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPairedCursorRows = "Keep different retries distinct and merge only identical projected tail arguments.";

    private static void VerifyPairedCursorRows()
    {
        const string source = """
            -module(paired_routes).
            -export([pick/3, retry/3, invoke/3, split/3, run/1, merge/3]).
            pick([{flag,_}|T], a, V) when is_list(V) -> merge(T,V);
            pick(T,a,V) when is_list(V) -> merge(T,V);
            pick([{opt,on}|T], b, V) -> merge(T,V);
            pick(T,b,V) -> merge(T,V);
            pick(_,K,_) -> {error,{missing,K}}.
            retry([{flag,_}|T],a,V) when is_list(V) -> merge(T,V);
            retry(T,a,V) -> merge(T,V);
            retry(_,K,_) -> {error,{missing,K}}.
            merge(A,B) -> {A,B}.
            invoke(M,A,B) ->
                case catch M:run(A) of
                    {ok,V} -> {ok,V};
                    {error,V} -> merge(V,A,B);
                    {'EXIT',Other} -> merge(Other,A,B)
                end.
            split(M,A,B) ->
                case catch M:run(A) of
                    {ok,V} -> {ok,V};
                    {error,V} -> merge(V,A,B);
                    {'EXIT',Other} -> merge(Other,B,A)
                end.
            merge(A,B,C) -> {A,B,C}.
            run(Value) -> Value.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "paired_routes.erl"));
        if (Body("pick").Any(item => Opcode(item) == GetTupleElement)
            || Body("pick").Count(item => Opcode(item) == IsTaggedTuple) != 1
            || Body("retry").Count(item => Opcode(item) == IsList) != 1
            || Body("invoke").Count(item => Opcode(item) == TailLocalCallWithFrame) != 1
            || Body("split").Count(item => Opcode(item) == TailLocalCallWithFrame) != 2
            || Body("split").Count(item => Opcode(item) == GetTupleElement) != 2)
        {
            throw new InvalidOperationException(WrongPairedCursorRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSelectedCandidate = "Keep the selected nested list item live above the tail through allocation.";

    private static void VerifySelectedCandidate()
    {
        const string source = """
            -module(candidate_scan).
            -export([choose/3]).
            choose(_, [], none) -> missing;
            choose(_, [], Best) -> {chosen,Best};
            choose(S,[[Name]|Rest],Best) ->
                case re:run(S,Name,[{capture,first}]) of
                    {match,_} when Best =:= none -> choose(S,Rest,Name);
                    {match,[{_,N}]} when N > length(Best) -> choose(S,Rest,Name);
                    {match,_} -> choose(S,Rest,Best);
                    nomatch -> choose(S,Rest,Best)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "candidate_scan.erl"));
        var allocation = Body("choose").First(item => Opcode(item) == Allocate);
        if (Value(Items(allocation, "Operands").First()) != 4
            || Value(Items(allocation, "Operands").Last()) != 6)
        {
            throw new InvalidOperationException(WrongSelectedCandidate);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFilteredInputs = "Filter before conversion and keep the open input check and the protected retry.";

    private static void VerifyFilteredInputs()
    {
        const string source = """
            -module(filtered_rows).
            -export([walk/1,open/1,format/1]).
            walk(Xs) -> [read(X) || X <- Xs, is_list(X)].
            read(L) when is_list(L), length(L) =< 5 ->
                case catch list_to_integer(L) of
                    I when is_integer(I) -> I;
                    _ -> L
                end;
            read(L) when is_list(L) -> L.
            open(L) when is_list(L), length(L) =< 5 ->
                case catch list_to_integer(L) of
                    I when is_integer(I) -> I;
                    _ -> L
                end;
            open(L) when is_list(L) -> L.
            format(T) ->
                case catch io_lib:format("~s",[T]) of
                    {'EXIT',_} -> lists:flatten(io_lib:format("~p",[T]));
                    Good -> lists:flatten(Good)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "filtered_rows.erl"));
        if (Body("read").Any(item => Opcode(item) == IsList)
            || !Body("read").Any(item => Opcode(item) == GcBifOne)
            || !Body("open").Any(item => Opcode(item) == IsList)
            || !Body("format").Any(item => Opcode(item) == AllocateHeap)
            || !Body("format").Any(item => Opcode(item) == TrimFrame))
        {
            throw new InvalidOperationException(WrongFilteredInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedArguments = "Keep derived call arguments and reuse only slots consumed before the result spill.";

    private static void VerifyCheckedArguments()
    {
        const string source = """
            -module(checked_values).
            -export([run/2,project/2,spill/2,retain/2]).
            run(P,Q) ->
                A = {P,Q},
                check(P,Q,A),
                {ok,X} = read(Q),
                [H,_|_] = parts(X),
                finish(P,H).
            project(R,B) ->
                {tag,A} = R,
                observe(R,B,A),
                take(A),
                [X,_|_] = parts(B),
                finish(B,X).
            check(P,Q,{P,Q}) -> ok.
            observe({tag,A},_,A) -> ok.
            take(A) -> {used,A}.
            read({yes,X}) -> {ok,X};
            read(Other) -> Other.
            parts(X) -> X.
            finish(A,B) -> {A,B}.
            pack(X) -> {ok,[X]}.
            spill(A,B) ->
                {ok,[R]} = pack(B),
                finish(parts(R),parts([A])).
            both(L,A) -> {L,A}.
            retain(A,B) ->
                {ok,[R]} = pack(B),
                finish(parts(R),both([A],A)).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_values.erl"));

        bool OverwritesSource(string name)
        {
            object[] body = Body(name);
            int cons = Array.FindIndex(body, item => Opcode(item) == PutList);
            object spill = body[cons + 1];

            return Opcode(spill) == Move
                && (string)Property(Items(spill, "Operands").Last(), "Kind") == "y"
                && Value(Items(body[cons], "Operands").First()) == Value(Items(spill, "Operands").Last());
        }

        if (!OverwritesSource("spill") || OverwritesSource("retain")
            || new[] { "run", "project" }.Any(name => !Body(name).Any(item => Opcode(item) == Move
                && (string)Property(Items(item, "Operands").First(), "Kind") == "y"
                && (string)Property(Items(item, "Operands").Last(), "Kind") == "x"
                && Value(Items(item, "Operands").Last()) == 2)))
        {
            throw new InvalidOperationException(WrongCheckedArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrderedInputs = "Only closed tuple inputs may be replaced with constants. Preserve the order of guarded calls.";

    private static void VerifyOrderedInputs()
    {
        const string source = """
            -module(ordered_inputs).
            -export([send/3,open/4,choice/2,twice/2,read/2,items/0,first/1,second/1]).
            send(A,B,C) -> closed(A,B,green,C).
            closed(A,B,K,C) ->
                Name = identity(A,B,K),
                Message = {push,A,B,K,C},
                reply(Name,Message).
            open(A,B,K,C) ->
                Name = identity(A,B,K),
                Message = {push,A,B,K,C},
                reply(Name,Message).
            identity(A,B,K) -> {K,A,B}.
            reply(Name,Message) -> {Name,Message}.
            choice(A,B) when is_atom(B) -> reply(first(A),second(B));
            choice(A,B) when is_list(B) -> reply(first(A),B).
            twice(A,B) when is_list(B) -> reply(first(A),second(B));
            twice(A,B) when is_atom(B) -> reply(first(A),B).
            first(A) -> self() ! {first,A}.
            second(B) -> self() ! {second,B}.
            items() -> get(items).
            read(M,Acc) ->
                case M:items() of
                    [] -> [M|Acc];
                    More -> reply(More,[M|Acc])
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "ordered_inputs.erl"));

        BigInteger Slots(string name) => Value(Items(Body(name).First(item => Opcode(item) == Allocate), "Operands").First());

        if (Slots("closed") != 3 || Slots("open") != 4 || Slots("read") != 2
            || Body("choice").Count(item => Opcode(item) == Swap) != 1
            || Body("twice").Count(item => Opcode(item) == Swap) != 1)
        {
            throw new InvalidOperationException(WrongOrderedInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRoutePairs = "Preserve each failed case location when option prefixes share successful continuations.";

    private static void VerifyRoutePairs()
    {
        const string source = """
            -module(route_pairs).
            -export([go/3]).
            go([],_,Bin) when is_binary(Bin) ->
                case get_value(Bin) of
                    {found,V,4,_} -> use(left,V,Bin);
                    {found,V,6,_} -> use(other,V,Bin);
                    {found,_,N,_} -> {error,{number,N}};
                    {missing,K,R} -> use(K,R,Bin)
                end;
            go([{mode,a}],_,Bin) when is_binary(Bin) ->
                case get_value(Bin) of
                    {found,V,4,_} -> use(right,V,Bin);
                    {found,V,6,_} -> use(other,V,Bin);
                    {found,_,N,_} -> {error,{number,N}};
                    {missing,K,R} -> use(K,R,Bin)
                end;
            go([{run,X}],_,Bin) when is_binary(Bin) ->
                case get_value(Bin,X) of
                    {found,V,4,_} -> use(right,V,Bin);
                    {found,V,6,_} -> use(other,V,Bin);
                    {found,_,N,_} -> {error,{number,N}};
                    {missing,K,R} -> use(K,R,Bin)
                end;
            go([{mode,a},{run,X}],_,Bin) when is_binary(Bin) ->
                case get_value(Bin,X) of
                    {found,V,4,_} -> use(right,V,Bin);
                    {found,V,6,_} -> use(other,V,Bin);
                    {found,_,N,_} -> {error,{number,N}};
                    {missing,K,R} -> use(K,R,Bin);
                    {lost,K,B,C} -> fail(K,C,B,Bin)
                end;
            go(Options,_,B) when is_binary(B) -> {error,{configuration,Options}};
            go(_,_,_) -> invalid.
            get_value(Bin) -> get(Bin).
            get_value(Bin,X) -> get({Bin,X}).
            use(X,Y,B) -> {X,Y,B}.
            fail(X,Y,Z,B) -> {Z,Y,X,B}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "route_pairs.erl"));
        if (Body("go").Count(item => Opcode(item) == SelectTupleArity) != 4
            || Body("go").Count(item => Opcode(item) == CaseEnd) != 4
            || Body("go").Count(item => Opcode(item) == IsBinary) != 5)
        {
            throw new InvalidOperationException(WrongRoutePairs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClosedBounds = "Use constant steps and nonempty list types only on proven closed inputs.";

    private static void VerifyClosedBounds()
    {
        const string source = """
            -module(selected_bounds).
            -export([fixed/2,open/3,feed/2,free/2]).
            fixed(Start,End) -> bound(Start,End,6*7).
            bound(Start,End,S) when Start+S =< End -> S;
            bound(Start,End,_) -> End-Start+1.
            open(Start,End,S) when Start+S =< End -> S;
            open(Start,End,_) -> End-Start+1.
            feed(K,V) -> size_of(K,[V]).
            size_of(K,Values) -> finish(K,Values,length(Values)).
            free(K,Values) -> finish(K,Values,length(Values)).
            finish(K,V,N) -> {K,V,N}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "selected_bounds.erl"));

        bool TypedLength(string name)
        {
            object input = Items(Body(name).First(i => Opcode(i) == GcBifOne), "Operands").ElementAt(3);

            return input.GetType().GetProperty("TypeIndex")!.GetValue(input) is int;
        }

        BigInteger Step(string name) =>
            Value(Items(Body(name).First(item => Opcode(item) == GcBifTwo), "Operands").ElementAt(4));

        if (Step("bound") != 42 || Step("open") != 2 || !TypedLength("size_of") || TypedLength("free"))
        {
            throw new InvalidOperationException(WrongClosedBounds);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongAtomSchedule = "Share equal argument schedules after atom selection and retain scalar checks on binary leaves.";

    private static void VerifyAtomSchedule()
    {
        const string source = """
            -module(atom_schedule).
            -export([choose/3, pick/2, decode/3, guard/2, bind/2]).
            choose(A,B,first) -> erlang:append_element(A,B);
            choose(A,B,other) -> erlang:insert_element(1,A,B);
            choose(A,B,third) -> erlang:append_element(A,B);
            choose(_,_,_) -> erlang:error(badarg).
            pick(alpha,X) -> local(alpha,X);
            pick(beta,_) -> <<0,0,0,0>>;
            pick(gamma,X) -> local(gamma,X);
            pick(Key,X) -> local(X,Key).
            local(A,B) -> {A,B}.
            decode(read,f,<<0,0,0,0>>) -> 0;
            decode(read,f,<<0,0,0,1>>) -> 1;
            decode(write,f,0) -> <<0,0,0,0>>;
            decode(write,f,1) -> <<0,0,0,1>>;
            decode(_,_,_) -> erlang:error(badarg).
            guard(a,X) when is_atom(X) -> local(a,X);
            guard(c,X) -> local(c,X);
            guard(b,_) -> no;
            guard(Key,X) -> local(X,Key).
            bind(first,{A,A}) -> A;
            bind(second,{_,B}) -> B;
            bind(other,X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "atom_schedule.erl"));
        if (Body("choose").Count(item => Opcode(item) == TailExternalCall) != 3
            || Body("pick").Count(item => Opcode(item) == TailLocalCall) != 2
            || Body("decode").Count(item => Opcode(item) == BinaryMatch) != 3
            || Body("decode").Count(item => Opcode(item) == ExactEqualTest) != 8
            || !Body("bind").Any(item => Opcode(item) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongAtomSchedule);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordSelect = "Generated record accessors must retain their source and restore the generator before recursion.";

    private static void VerifyRecordSelect()
    {
        const string source = """
            -module(record_select).
            -compile({parse_transform, diameter_exprecs}).
            -record(point, {x=0,y=1,z=2}).
            -record(edge, {start,finish}).
            -export_records([point,edge]).
            -export([zero/0]).
            -file("geometry.hrl", 35).
            zero() -> #point{}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_select.erl"));
        var cursor = Body("-#get-point/2-lc$^0/1-0-");
        int trim = Array.FindIndex(cursor, item => Opcode(item) == TrimFrame);
        if (trim < 0 || Opcode(cursor[trim + 2]) != Line
            || cursor.Skip(trim).Count(item => Opcode(item) == Line) != 1
            || Opcode(cursor[trim + 3]) != LocalCall
            || Body("#get-point").Count(item => Opcode(item) == SelectValue) != 1
            || Body("#set-point").Count(item => Opcode(item) == UpdateRecord) != 3)
        {
            throw new InvalidOperationException(WrongRecordSelect);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && Convert.ToInt32(Property(item, "Arity")) == 2);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMailProjection = "Keep projected operands live through both sends and restore the generator line after a mapped call.";

    private static void VerifyMailProjection()
    {
        const string source = """
            -module(mail_projection).
            -export([select/2, query/2, notify/3, project/2]).
            select(point,{X,_}) -> X;
            select(left,X) -> X;
            select(mid,X) -> X;
            select(right,X) -> X.
            query(N,{P,_,_}) ->
                P ! {ask,N,self()},
                receive {answer,X} -> X end.
            notify(K,V,{P,R,_}) ->
                R ! ready,
                P ! {result,K,V},
                ok.
            project(Xs,Env) -> [combine(X,Env)
                               || X <- Xs].
            combine(X,Y) -> {X,Y}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mail_projection.erl"));
        var cursor = Body("-project/2-lc$^0/1-0-");
        int trim = Array.FindIndex(cursor, item => Opcode(item) == TrimFrame);
        if (!Body("select").Any(item => Opcode(item) == SelectValue)
            || Body("notify").Count(item => Opcode(item) == GetTupleElement) != 2
            || Body("notify").Count(item => Opcode(item) == TrimFrame) != 1
            || !Body("query").Any(item => Opcode(item) == LoopReceive)
            || trim < 0 || Opcode(cursor[trim + 2]) != Line || cursor.Skip(trim).Count(item => Opcode(item) == Line) != 1)
        {
            throw new InvalidOperationException(WrongMailProjection);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPayloadOrder = "A request using its projected value cannot be scheduled before the projection.";

    private static void VerifyPayloadOrder()
    {
        const string source = """
            -module(payload_order).
            -export([forward/2, using/2, wrong/2, continuation/3, wrap/2]).
            forward(X,Y) ->
                case lookup(X) of
                    {ok,P} -> call(P,{arg,Y});
                    Error -> Error
                end.
            using(X,Y) ->
                case lookup(X) of
                    {ok,P} -> call(P,{P,Y});
                    Error -> Error
                end.
            wrong(X,Y) ->
                case lookup(X) of
                    {ok,P} when is_atom(P) -> call(P,{arg,Y});
                    Error -> Error
                end.
            lookup(Key) -> erlang:get(Key).
            call(A,B) -> {A,B}.
            continuation(A,B,C) ->
                later(fun Next() -> later(Next,A,B,C) end,A,B,C).
            later(F,A,B,C) -> {F,A,B,C}.
            wrap(A,B) -> later(fun() -> B end,A,B,b).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "payload_order.erl"));
        var forward = Body("forward");
        int tuple = Array.FindIndex(forward, op => Opcode(op) == PutTuple);
        var dependent = Body("using");
        if (tuple < 0 || Opcode(forward[tuple + 1]) != GetTupleElement || forward.Any(op => Opcode(op) == Swap)
            || Array.FindIndex(dependent, op => Opcode(op) == GetTupleElement) is not (>= 0)
            || Array.FindIndex(dependent, op => Opcode(op) == GetTupleElement) >= Array.FindIndex(dependent, op => Opcode(op) == PutTuple)
            || Body("-continuation/3-Next/0-0-").Count(op => Opcode(op) == Swap) != 2)
        {
            throw new InvalidOperationException(WrongPayloadOrder);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTupleSources = "Only consume untested tuples from a generator with a dominating exact-width producer.";

    private static void VerifyTupleSources()
    {
        const string source = """
            -module(tuple_sources).
            -export([group/1, unknown/1, prefix/1]).
            group(Input) ->
                Pairs = [{X,N} || {X,N} <- Input, is_list(X), is_integer(N), N > 0],
                First = [Xs || {Xs,_} <- Pairs],
                Flat = [{X,N} || {Xs,N} <- Pairs, X <- Xs],
                {First,Flat}.
            unknown(Input) ->
                Mixed = [X || X <- Input, is_tuple(X)],
                [Y || {_,Y} <- Mixed].
            prefix("a") -> e;
            prefix("ab") -> b;
            prefix("ac") -> c;
            prefix(_) -> no.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tuple_sources.erl"));
        var known = Body("-group/1-lc$^2/1-2-");
        var unknown = Body("-unknown/1-lc$^1/1-1-");
        if (known.Count(op => Opcode(op) == GetTupleElement) != 2
            || known.Any(op => Opcode(op) is IsTuple or TestArity)
            || !unknown.Any(op => Opcode(op) == TestArity)
            || !Body("-group/1-lc$^0/1-0-").Any(op => Opcode(op) == TestArity))
        {
            throw new InvalidOperationException(WrongTupleSources);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMeasuredSegment = "Dynamic binary segment extraction needs a match context without serialized binary size metadata.";

    private static void VerifyMeasuredSegment()
    {
        const string source = """
            -module(measured_segment).
            -export([scan/2]).
            scan(Input,Mode) ->
                maybe
                    {yes, <<"AB",Tag:2/bytes,N:16/little>>} ?= read(Input,6),
                    {yes, <<Body:N/bytes>>} ?= read(Input,N),
                    try check(Body,Mode) of
                        <<X:2/bytes,_/bits>> -> {result,X,Tag};
                        <<_/bits>> -> short
                    catch
                        error:_ -> caught
                    end
                else
                    {yes, <<_/bits>>} -> invalid;
                    done -> short;
                    {fail,_}=E -> E
                end.
            read({H,_},6) -> H;
            read({_,B},_) -> B.
            check(_,raise_it) -> erlang:error(badarg);
            check(B,pass) -> B.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "measured_segment.erl"));
        var scan = Body("scan");
        var get = scan.Single(op => Opcode(op) == GetBinarySegment);
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        var operands = Items(get, "Operands").ToArray();
        if (Property(operands[1], "TypeIndex") is not int context
            || (int)Property(types[context], "MetadataFlags") != 0
            || Property(operands[3], "TypeIndex") is not int width
            || (long)Property(types[width], "Minimum") != 0 || (long)Property(types[width], "Maximum") != ushort.MaxValue)
        {
            throw new InvalidOperationException(WrongMeasuredSegment);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedKeys = "A previously bound tuple field must reject mismatches inside the try expression.";

    private static void VerifyProtectedKeys()
    {
        const string source = """
            -module(protected_keys).
            -export([lookup/1,retire/2,verify/2]).
            lookup(Key) ->
                try ets:lookup(local_keys, Key) of
                    [{Key,V}] -> V;
                    [] -> missing
                catch _:_ -> missing end.
            retire(Key,Expected) ->
                case try ets:lookup(local_keys, Key) of
                         [{Key,V}] -> V;
                         [] -> missing
                     catch _:_ -> missing end of
                    missing -> ok;
                    Expected ->
                        true = ets:delete(local_keys, Key),
                        true = ets:delete(local_keys, Expected)
                end,
                erase(Expected).
            verify(Key,Expected) ->
                case try ets:lookup(local_keys, Key) of
                         [{Key,Expected}] -> Expected;
                         [] -> missing
                     catch _:_ -> missing end of
                    missing -> ok;
                    Expected ->
                        true = ets:delete(local_keys, Key),
                        true = ets:delete(local_keys, Expected)
                end,
                erase(Expected).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_keys.erl"));
        var bound = Body("verify");
        var fresh = Body("retire");
        if (bound.TakeWhile(op => Opcode(op) != TryCaseEnd).Count(op => Opcode(op) == ExactEqualTest) != 2
            || !bound.Any(op => Opcode(op) == TryCaseEnd)
            || !fresh.Any(op => Opcode(op) == ExactNotEqualTest)
            || Array.FindIndex(fresh, op => Opcode(op) == InitYRegisters)
                <= Array.FindIndex(fresh, op => Opcode(op) == ExactNotEqualTest)
            || Body("lookup").Count(op => Opcode(op) == TryCaseEnd) != 1)
        {
            throw new InvalidOperationException(WrongProtectedKeys);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongIntegerBounds = "Each integer projection requires its own type and lower bound before the fallback.";

    private static void VerifyIntegerBounds()
    {
        const string source = """
            -module(interval_entry).
            -export([verify/1, bounded/1, counter/3, skip/2, pick/2]).
            verify(X) when is_integer(X), X >= 4 -> ok;
            verify({A,B}) when is_integer(A), A >= 1, is_integer(B), B >= -2 -> ok;
            verify(X) -> other(X,no).
            other(_,V) -> V.
            bounded(X) when is_integer(X), X >= 0 -> valid;
            bounded({A,B}) when is_integer(A), A >= 2, is_integer(B), B >= 3 -> valid;
            bounded(X) -> other(X,false).
            counter([],X,Y) -> {X,Y};
            counter([33|Xs],X,_) -> counter(Xs,X+1,2);
            counter([_|Xs],X,Y) -> counter(Xs,X,Y+2).
            skip([],X) -> X;
            skip([33|Xs],X) -> skip(Xs,X+2);
            skip([_|Xs],X) -> skip(Xs,X).
            pick(X,_Z) ->
                case sample(X) of
                    {error,{exists,V}} -> {ok,V};
                    Other -> Other
                end.
            sample(X) -> get(X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "interval_entry.erl"));
        var bounded = Body("bounded");
        var pick = Body("pick");
        if (bounded.Count(op => Opcode(op) == IsInteger) != 3
            || bounded.Count(op => Opcode(op) == IsGreaterOrEqual) != 3
            || Body("counter").Count(op => Opcode(op) == GetList) != 1
            || !Body("skip").Any(op => Opcode(op) == IsNil)
            || pick.Count(op => Opcode(op) == IsTaggedTuple) != 2
            || Array.FindLastIndex(pick, op => Opcode(op) == GetTupleElement) <= Array.FindIndex(pick, op => Opcode(op) == TestHeap))
        {
            throw new InvalidOperationException(WrongIntegerBounds);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPredicateFallback = "A short circuit predicate returns the last test result and preserves both tagged alternatives.";

    private static void VerifyPredicateFallback()
    {
        const string source = """
            -module(tagged_choice).
            -export([choose/2,helper/1,take/1]).
            choose(a,X) when is_integer(X), X >= 0 -> true;
            choose(a,{A,B}) when is_integer(A), A >= 1, is_integer(B), B >= 1 -> true;
            choose(b,true) -> true;
            choose(c,X) -> helper(X);
            choose(d,X) -> take(X);
            choose(e,true) -> true;
            choose(_,_) -> false.
            helper(X) -> is_list(X) orelse is_binary(X).
            take(X) -> is_list(X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_choice.erl"));
        var helper = Body("helper");
        if (helper.Count(op => Opcode(op) == IsList) != 1
            || helper.Count(op => Opcode(op) == BifOne) != 1
            || Body("choose").Count(op => Opcode(op) == IsInteger) != 3)
        {
            throw new InvalidOperationException(WrongPredicateFallback);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOwnerCheck = "Map matching must guard the owner read and retain a failure path for unproven inputs.";

    private static void VerifyOwnerCheck()
    {
        const string source = """
            -module(map_owner).
            -record(handle,{id,data}).
            -export([read/1,release/1,pass/1]).
            read(#handle{data=D}) ->
                #{who:=P}=D,
                case self() of
                    P -> D;
                    _ -> error(owner)
                end.
            release(H) -> cancel(read(H)).
            cancel(#{status:=none}) -> ok;
            cancel(#{status:=Key}) -> _=erlang:put(Key,cancelled), done.
            pass(#{status:=none}) -> ok;
            pass(#{status:=Key}) -> _=erlang:put(Key,cancelled), done.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "map_owner.erl"));
        var read = Body("read");
        if (read.Count(op => Opcode(op) == IsMap) != 1
            || read.Count(op => Opcode(op) == GetMapElements) != 1
            || read.Any(op => Opcode(op) == Allocate)
            || !Body("pass").Any(op => Opcode(op) == IsMap))
        {
            throw new InvalidOperationException(WrongOwnerCheck);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongLengthCounter = "Only a closed loop with bounded initial and recursive values may annotate both comparison operands.";

    private static void VerifyLengthCounter()
    {
        const string source = """
            -module(callback_lengths).
            -export([run/1,open/2]).
            run(Pairs) -> longest(Pairs,1).
            longest([],N) -> N;
            longest([{K,_}|Tail],N) when is_atom(K) ->
                Size=length(atom_to_list(K)),
                if Size > N -> longest(Tail,Size);
                   true -> longest(Tail,N)
                end.
            open([],N) -> N;
            open([{K,_}|Tail],N) when is_atom(K) ->
                Size=length(atom_to_list(K)),
                if Size > N -> open(Tail,Size);
                   true -> open(Tail,N)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_lengths.erl"));
        var known = Body("longest").Single(op => Opcode(op) == IsLess);
        var open = Body("open").Single(op => Opcode(op) == IsLess);
        if (!Items(known, "Operands").Skip(1).All(Typed)
            || Typed(Items(open, "Operands").ElementAt(1)))
        {
            throw new InvalidOperationException(WrongLengthCounter);
        }

        static bool Typed(object item)
        {
            return item.GetType().GetProperty("TypeIndex")!.GetValue(item) is int;
        }

        if (Body("longest").Any(op => Opcode(op) == InitYRegisters))
        {
            throw new InvalidOperationException(WrongLengthCounter);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSizedAlternatives = "Check function arity and copy the record before passing it to a private updater.";

    private static void VerifySizedAlternatives()
    {
        const string source = """
            -module(sized_updates).
            -record(packet,{length,kind,flag}).
            -export([set/4,override/2]).
            set(P,K,B,[]) ->
                case B of
                    [] -> R=P#packet{length="e"}, override(R,K);
                    <<>> -> R=P#packet{length="b"}, override(R,K);
                    {F,_} when is_function(F,2) -> R=P#packet{kind=K}, clear(R);
                    _ -> P#packet{length=bytes(B),kind=K}
                end;
            set(_,_,_,Value) -> Value.
            bytes(B) when is_binary(B) -> integer_to_list(byte_size(B));
            bytes(L) when is_list(L) -> integer_to_list(iolist_size(L)).
            override(P,[]) -> P;
            override(P,K) -> P#packet{kind=K}.
            clear(P=#packet{flag=keep}) -> P;
            clear(P) -> P#packet{length=undefined}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "sized_updates.erl"));
        var updates = Body("set");
        if (updates.Count(op => Opcode(op) == UpdateRecord) != 4
            || !updates.Any(op => Opcode(op) == IsFunctionWithArity)
            || Body("clear").Any(op => Opcode(op) == IsTaggedTuple)
            || !Body("override").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongSizedAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReturningClosure = "A terminal callback returns through the current frame without another slot shuffle.";

    private static void VerifyReturningClosure()
    {
        const string source = """
            -module(callback_return).
            -export([make/4]).
            make(I,Key,Hit,Miss) ->
                fun(Id,Row) ->
                    case element(I,Row) of
                        active -> apply_effect(Key,Id), Hit(Id);
                        _ -> Miss(Id), ok
                    end
                end.
            apply_effect(K,V) -> put(K,V).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_return.erl"));
        var lifted = Body("-make/4-fun-0-");
        if (lifted.Count(op => Opcode(op) == CallFun) != 2
            || lifted.Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongReturningClosure);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrderedIntervals = "Only disjoint intervals can bypass earlier tests and return the final upper comparison.";

    private static void VerifyOrderedIntervals()
    {
        const string source = """
            -module(interval_order).
            -export([one/1,pick/1,overlap/1]).
            one(V) when 3 =< V andalso V =< 9 -> true;
            one(_) -> false.
            pick(V) when 10 =< V andalso V =< 20 -> true;
            pick(V) when V >= 30 andalso 40 >= V -> true;
            pick(V) when 1 =< V andalso V =< 5 -> true;
            pick(_) -> false.
            overlap(V) when 10 =< V andalso V =< 20 -> true;
            overlap(V) when V >= 30 andalso 40 >= V -> true;
            overlap(V) when 1 =< V andalso V =< 50 -> true;
            overlap(_) -> false.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "interval_order.erl"));
        if (Body("pick").Count(op => Opcode(op) == BifTwo) != 2
            || Body("one").Count(op => Opcode(op) == BifTwo) != 1
            || Body("overlap").Count(op => Opcode(op) == IsGreaterOrEqual) != 6)
        {
            throw new InvalidOperationException(WrongOrderedIntervals);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMappedExit = "A previously bound value in an exception pattern must be compared after a protected apply.";

    private static void VerifyMappedExit()
    {
        const string source = """
            -module(service_relay).
            -export([invoke/3,checked/3,wrap/0]).
            invoke(Service,Method,Arg) ->
                try Service:Method(Arg) of Value -> Value
                catch exit:{absent,_} -> unavailable end.
            checked(Service,Method,Arg) ->
                try Service:Method(Arg) of Value -> Value
                catch exit:{absent,Arg} -> unavailable end.
            wrap() ->
                try lists:flatten(lists:map(fun(X) -> X:module_info() end, source())) of Value -> Value
                catch exit:{absent,_} -> unavailable end.
            source() -> exit({absent,test}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "service_relay.erl"));
        var wrap = Body("wrap");
        int closure = Array.FindIndex(wrap, op => Opcode(op) == MakeFun);
        if (closure < 1 || Opcode(wrap[closure - 1]) != InitYRegisters || Opcode(wrap[closure + 1]) != TryEnter
            || Body("invoke").Count(op => Opcode(op) == Swap) != 2
            || Body("invoke").Any(op => Opcode(op) == GetTupleElement)
            || !Body("checked").Any(op => Opcode(op) == GetTupleElement))
        {
            throw new InvalidOperationException(WrongMappedExit);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMaskedAlternatives = "A masked comparison can skip a row only when the two list heads are independent.";

    private static void VerifyMaskedAlternatives()
    {
        const string source = """
            -module(masked_rows).
            -export([check/3,unequal/3]).
            check(_,[],_) -> yes;
            check([X|Xs],[X|Ys],[use|Ms]) -> check(Xs,Ys,Ms);
            check([X|Xs],[X|Ys],[]) -> check(Xs,Ys,[]);
            check([_|Xs],[_|Ys],[skip|Ms]) -> check(Xs,Ys,Ms);
            check(_,_,_) -> no.
            unequal(_,[],_) -> yes;
            unequal([X|Xs],[X|Ys],[use|Ms]) -> unequal(Xs,Ys,Ms);
            unequal([X|Xs],[X|Ys],[]) -> unequal(Xs,Ys,[]);
            unequal([A|Xs],[A|Ys],[skip|Ms]) -> unequal(Xs,Ys,Ms);
            unequal(_,_,_) -> no.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "masked_rows.erl"));
        if (Body("check").Count(op => Opcode(op) == GetList) != 3
            || !Body("check").Any(op => Opcode(op) == SelectValue)
            || Body("unequal").Count(op => Opcode(op) == ExactEqualTest) < 3)
        {
            throw new InvalidOperationException(WrongMaskedAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSiblingBindings = "Only a fresh catch pattern can ignore the original stack when another branch binds the same name.";

    private static void VerifySiblingBindings()
    {
        const string source = """
            -module(throw_scope).
            -export([pick/1,same/1]).
            pick(X) ->
                case X of
                    {early,Reason} -> Reason;
                    {later,Value} ->
                        try fail(Value)
                        catch throw:{bad,Reason} -> {error,Reason} end
                end.
            fail(Value) -> throw({bad,Value}).
            same(X) ->
                case X of
                    {early,Reason} -> Reason;
                    {later,Reason} ->
                        try bound(Reason)
                        catch throw:{bad,Reason} -> {error,Reason} end
                end.
            bound(Value) -> throw({bad,{wrapped,Value}}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "throw_scope.erl"));
        if (Value(Items(Body("fail").Single(op => Opcode(op) == TailExternalCall), "Operands").First()) != 3
            || Value(Items(Body("bound").Single(op => Opcode(op) == TailExternalCall), "Operands").First()) != 1)
        {
            throw new InvalidOperationException(WrongSiblingBindings);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPairStream = "Only proven two-element producers may bypass a match in a recursive stream.";

    private static void VerifyPairStream()
    {
        const string source = """
            -module(pair_stream).
            -export([walk/1,unproven/1]).
            walk(stop) -> [];
            walk(P) ->
                {Head,Rest}=next(P),
                [Head|walk(Rest)].
            next({K,V}) -> {K,V};
            next(Key) -> {Key,stop}.
            unproven(stop) -> [];
            unproven(P) ->
                {Head,Rest}=get(P),
                [Head|unproven(Rest)].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_stream.erl"));
        var known = Body("walk");
        var unknown = Body("unproven");
        if (known.Any(op => Opcode(op) is IsTuple or TestArity or BadMatch)
            || known.Count(op => Opcode(op) == GetTupleElement) != 2
            || !unknown.Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongPairStream);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPairContext = "Protect the producer call and retain the original tuple for rejected case branches.";

    private static void VerifyPairContext()
    {
        const string source = """
            -module(pair_context).
            -export([run/1,collect/2,receive_one/1]).
            run(P) ->
                case catch lookup(P) of
                    {bad,Detail} -> {error,Detail,get(error_key)};
                    Output -> {ok,Output,get(ok_key)}
                end.
            lookup(P) -> get(P).
            collect(stop,Acc) -> lists:reverse(Acc);
            collect(P,Acc) ->
                case catch lookup(P) of
                    {bad,Info} -> {bad,Info};
                    {Item,Rest} when is_tuple(Item) -> collect(Rest,[Item|Acc])
                end.
            receive_one(stop) -> {{last,get(ok_key)},stop};
            receive_one(P) when is_list(P) ->
                case catch lookup(P) of
                    {bad,Info} -> {{failed,Info,get(error_key)},none};
                    {Token,Rest} when is_tuple(Token) -> {{ok,[Token],get(ok_key)},Rest}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_context.erl"));
        var collect = Body("collect");
        var run = Body("run");
        if (Array.FindIndex(collect, op => Opcode(op) == CatchEnd) >= Array.FindIndex(collect, op => Opcode(op) == TestArity)
            || !collect.Any(op => Opcode(op) == CatchEnd)
            || !collect.Any(op => Opcode(op) == TailLocalCallWithFrame)
            || !Body("receive_one").Any(op => Opcode(op) == IsList)
            || run.Count(op => Opcode(op) == IsTaggedTuple) != 1)
        {
            throw new InvalidOperationException(WrongPairContext);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRangeFilter = "Keep the nil checks for open filter inputs while sharing the head selection.";

    private static void VerifyRangeFilter()
    {
        const string source = """
            -module(range_filter).
            -export([digits/2,sub/2]).
            digits([C|T],A) when 10 =< C, C =< 19 -> digits(T,[C|A]);
            digits([C|T],A) when 31 =< C, C =< 34 -> digits(T,[C|A]);
            digits([5|T],A) -> digits(T,A);
            digits([_|_],_) -> false;
            digits([],A) -> {ok,A}.
            sub([C|T],A) when C =:= 4; C =:= 6 -> sub(T,[C|A]);
            sub([5|T],A) -> sub(T,A);
            sub([_|_],_) -> false;
            sub([],A) -> {ok,A}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "range_filter.erl"));
        if (!Body("sub").Any(op => Opcode(op) == SelectValue)
            || !Body("sub").Any(op => Opcode(op) == IsNil)
            || !Body("digits").Any(op => Opcode(op) == IsNil)
            || Body("digits").Count(op => Opcode(op) == GetList) != 1)
        {
            throw new InvalidOperationException(WrongRangeFilter);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedMapTransition = "Only a closed map and record transition can share a lookup and postpone its frame.";

    private static void VerifyCheckedMapTransition()
    {
        const string source = """
            -module(state_step).
            -export([apply_step/2,unchecked/2,check/1]).
            -record(cell,{x,data}).
            check(fail) -> bad;
            check(_) -> ok.
            apply_step(#{check:=_}=Args,#cell{}=State) -> step(Args,State).
            step(#{x:=X},#cell{x=X}=S) -> {changed,S};
            step(#{x:=N},#cell{data=D}=S) when map_size(D) =:= 0 ->
                ok = state_step:check(N),
                {changed,S#cell{x=N}};
            step(#{},#cell{}) -> rejected.
            unchecked(#{x:=X},#cell{x=X}=S) -> {changed,S};
            unchecked(#{x:=N},#cell{data=D}=S) when map_size(D) =:= 0 ->
                ok = state_step:check(N),
                {changed,S#cell{x=N}};
            unchecked(#{},#cell{}) -> rejected.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "state_step.erl"));
        var step = Body("step");
        var open = Body("unchecked");
        if (step.Count(op => Opcode(op) == GetMapElements) != 1
            || step.Any(op => Opcode(op) is IsMap or IsTaggedTuple)
            || !step.Any(op => Opcode(op) == BadMatch)
            || !open.Any(op => Opcode(op) == IsTaggedTuple)
            || !open.Any(op => Opcode(op) == IsMap))
        {
            throw new InvalidOperationException(WrongCheckedMapTransition);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedGenerator = "Only a dominating list producer with the same tuple width can elide a generator shape test.";

    private static void VerifyProjectedGenerator()
    {
        const string source = """
            -module(filtered_source).
            -export([pick/1,keep/1,open/1]).
            pick(L) ->
                Rows=[{X,ok} || X <- L],
                [R || {A,_}=R <- Rows, A =/= none].
            keep(L) ->
                Rows=lists:sort(L),
                [[A,":",B,"."] || {A,B} <- Rows].
            open(L) -> [R || {A,_}=R <- L, A =/= none].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "filtered_source.erl"));
        var known = Body("-pick/1-lc$^1/1-1-");
        var open = Body("-open/1-lc$^0/1-0-");
        if (!known.Any(op => Opcode(op) == GetTupleElement)
            || known.Any(op => Opcode(op) is TestArity or IsTuple)
            || !open.Any(op => Opcode(op) == TestArity)
            || !open.Any(op => Opcode(op) == IsNil)
            || !Body("-keep/1-lc$^0/1-0-").Any(op => Opcode(op) == TestArity))
        {
            throw new InvalidOperationException(WrongProjectedGenerator);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedQuotient = "Check the threshold before the effect and divide only after it returns.";

    private static void VerifyGuardedQuotient()
    {
        const string source = """
            -module(guarded_quotient).
            -export([show/2,indent/1]).
            show(Key,N) ->
                if N > 3 -> note(Key), io_lib:format("~w",[N/4]); true -> none end.
            note(Key) -> erase(Key).
            indent(N) when is_integer(N), N >= 2 -> lists:reverse(lists:duplicate(N*2,x));
            indent(_) -> [].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_quotient.erl"));
        var show = Body("show");
        int compare = Array.FindIndex(show, op => Opcode(op) == IsLess);
        int call = Array.FindIndex(show, op => Opcode(op) == LocalCall);
        int divide = Array.FindIndex(show, op => Opcode(op) == FloatDivide);
        if (compare < 0 || compare >= call || call >= divide
            || !Body("indent").Any(op => Opcode(op) == IsInteger))
        {
            throw new InvalidOperationException(WrongGuardedQuotient);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedListSaves = "Reserve list head and tail slots after the surviving recursive arguments.";

    private static void VerifyProjectedListSaves()
    {
        const string source = """
            -module(list_slots).
            -export([filter/2, walk/3, open/3]).
            filter(Input,Ex) -> scan(Input,Ex,[]).
            scan([],_,Out) -> Out;
            scan([{K,V}|Next],Ex,Out) ->
                case lists:member(K,Ex) of
                    true -> scan(Next,Ex,Out);
                    false -> scan(Next,Ex,[{K,V}|Out])
                end.
            walk([],_,_) -> done;
            walk([{K,_}|Next],Op,Data) ->
                case choose(K,Op,Data) of
                    {halt,_}=Result -> Result;
                    _ -> walk(Next,Op,Data)
                end.
            choose(stop,_,Value) -> {halt,Value};
            choose(_,_,_) -> go.
            open([],_,V) -> V;
            open([{K,V}|Next],F,Acc) ->
                case F(K) of true -> open(Next,F,[V|Acc]); false -> open(Next,F,Acc) end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "list_slots.erl"));
        var scan = Body("scan");
        var walk = Body("walk");
        var dynamicCall = Body("open");
        if (!HasSaves(scan, [3, 4, 2, 1])
            || !HasSaves(walk, [4, 2, 1])
            || !HasSaves(dynamicCall, [6, 4, 2, 1])
            || !dynamicCall.Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongProjectedListSaves);
        }

        static bool HasSaves(object[] ops, int[] expected)
        {
            int start = Array.FindIndex(ops, op => Opcode(op) == Allocate);
            if (start < 0 || start + expected.Length >= ops.Length)
            {
                return false;
            }

            for (int i = 0; i < expected.Length; i++)
            {
                object move = ops[start + 1 + i];
                if (Opcode(move) != Move || Value(Items(move, "Operands").First()) != expected[i]
                    || Value(Items(move, "Operands").Last()) != i)
                {
                    return false;
                }
            }

            return true;
        }

        if (!scan.Any(op => Opcode(op) == PutList))
        {
            throw new InvalidOperationException(WrongProjectedListSaves);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDelayedListSelector = "Keep X0 alive while reading a checked list selector and preserve the rejected value.";

    private static void VerifyDelayedListSelector()
    {
        const string source = """
            -module(list_pair).
            -export([update/2]).
            -record(row,{key=[],counter=[],data=[]}).
            update({enter,Name,V},#row{key=K,counter=C,data=D}=S) ->
                Result=lists:reverse(V),
                {N,T}=case C of [] -> {1,[1]}; [H|R] -> {H,[1,H+1|R]} end,
                S#row{key=[{Name,N}|K],counter=T,data=[Result|D]};
            update({drop,_},#row{key=[_|Rest]}=S) -> S#row{key=Rest};
            update({reset},S) -> S#row{counter=[]};
            update(clear,S) -> S#row{data=[]};
            update(_,S) -> S.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "list_pair.erl"));
        var ops = Body("update");
        int call = Array.FindIndex(ops, op => Opcode(op) == ExternalCall);
        if (call < 0 || Opcode(ops[call + 1]) != GetTupleElement
            || Value(Items(ops[call + 1], "Operands").Last()) != 1
            || Opcode(ops[call + 2]) != Move
            || !ops.Any(op => Opcode(op) == CaseEnd && Value(Items(op, "Operands").First()) == 1))
        {
            throw new InvalidOperationException(WrongDelayedListSelector);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConstrainedKeyPairs = "Keep the full pair for failures, test both widths and trim the first lookup before the next call.";

    private static void VerifyConstrainedKeyPairs()
    {
        const string source = """
            -module(key_pairs).
            -export([emit/2, numeric/2]).
            emit(L,T) ->
                {first,A}=lists:keyfind(first,1,L),
                {second,B}=lists:keyfind(second,1,L),
                {fmt,[T,A,B]}.
            numeric(L,T) ->
                {1,A}=lists:keyfind(1,1,L),
                {second,B}=lists:keyfind(second,1,L),
                {fmt,[T,A,B]}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "key_pairs.erl"));

        static bool IsPair(object[] ops) =>
            ops.Count(op => Opcode(op) == TrimFrame) == 1
            && ops.Count(op => Opcode(op) == TestArity) == 2
            && ops.Count(op => Opcode(op) == GetTupleElement) == 2
            && ops.Count(op => Opcode(op) == BadMatch) == 2;

        if (!IsPair(Body("emit")) || !IsPair(Body("numeric")))
        {
            throw new InvalidOperationException(WrongConstrainedKeyPairs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMeasuredPrefix = "Measure each binary once and preserve the rest of the generator across construction.";

    private static void VerifyMeasuredPrefix()
    {
        const string source = """
            -module(byte_prefixes).
            -export([prefix/1,pack/1]).
            prefix(L) -> iolist_to_binary([[<<(byte_size(B)):16,B/binary>> || B <- binary:split(list_to_binary(L), <<",">>, [global])], <<0>>]).
            pack(L) -> [<<(bit_size(B)):16,B/bitstring>> || B <- L].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "byte_prefixes.erl"));
        var items = Body("-prefix/1-lc$^0/1-0-");
        if (!items.Any(op => Opcode(op) == GetList && Value(Items(op, "Operands").Last()) == 0)
            || !items.Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("prefix").Any(op => Opcode(op) == GetList))
        {
            throw new InvalidOperationException(WrongMeasuredPrefix);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCursorNumbers = "Discard failed longer digit rows without consuming the first digit or reserving a frame before the lookup.";

    private static void VerifyCursorNumbers()
    {
        const string source = """
            -module(cursor_values).
            -export([read/2]).
            read([A,B|Cs],P) when A >= 48,A =< 51,B >= 48,B =< 55 ->
                V=A*8+B-432, {V,Cs,P};
            read([A|Cs],P) when A >= 48,A =< 55 ->
                {A-48,Cs,P};
            read([120,C|Cs],P) ->
                if C >= 65,C =< 75 -> {C-65,Cs,P}; true -> error end;
            read([94,C|Cs],P) ->
                if C >= 64,C =< 95 -> {C-64,Cs,P}; true -> error end;
            read([C|Cs],P) ->
                case decode(C) of X when X > 0 -> {X,Cs,P}; _ -> error end;
            read([],_) -> empty.
            decode(90) -> 42;
            decode(_) -> 0.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cursor_values.erl"));
        var ops = Body("read");
        int frame = Array.FindIndex(ops, op => Opcode(op) == Allocate);
        if (frame < 0 || Value(Items(ops[frame], "Operands").First()) != 2
            || ops.Take(frame).Count(op => Opcode(op) == GetList) != 4
            || ops.Count(op => Opcode(op) == Allocate) != 1)
        {
            throw new InvalidOperationException(WrongCursorNumbers);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSingletonFields = "Keep the original record input for failed edits and share the literal size and index exits.";

    private static void VerifySingletonFields()
    {
        const string source = """
            -module(literal_fields).
            -export([edit/2,props/1,msg/2,send/1]).
            -record(box,{item}).
            edit(L,R) when is_list(L) -> lists:foldl(fun edit/2,R,L);
            edit({item,V},R) -> R#box{item=V}.
            props(fields) -> [item];
            props(size) -> 2;
            props({index,item}) -> 2.
            msg(13,turn) -> left;
            msg(13,stop) -> right;
            msg(_,_) -> wait.
            send(aa) -> io_lib:write(aa);
            send(bb) -> io_lib:write(bb);
            send(cc) -> io_lib:write(cc);
            send(_) -> erlang:error(no_key).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "literal_fields.erl"));
        if (Body("edit").Count(op => Opcode(op) == IsTaggedTuple) != 2
            || Body("edit").Any(op => Opcode(op) == Allocate)
            || !Body("edit").Any(op => Opcode(op) == UpdateRecord)
            || Body("props").Count(op => Opcode(op) == Return) != 2
            || !Body("props").Any(op => Opcode(op) == ExactNotEqualTest)
            || !Body("msg").Any(op => Opcode(op) == SelectValue)
            || Body("msg").Count(op => Opcode(op) == ExactEqualTest) != 1
            || Body("send").Count(op => Opcode(op) == TailExternalCall) != 4
            || !Body("send").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongSingletonFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMixedByteDispatch = "Select a small binary group by its squeezed key, with an exact end test before each atom column.";

    private static void VerifyMixedByteDispatch()
    {
        const string source = """
            -module(wire_matrix).
            -export([lookup/3]).
            lookup(unpack,a,<<11,12,2>>) -> 2;
            lookup(unpack,b,<<11,12,2>>) -> 2;
            lookup(unpack,b,<<11,12,5>>) -> 5;
            lookup(pack,a,2) -> <<11,12,2>>;
            lookup(pack,b,2) -> <<11,12,2>>;
            lookup(pack,b,5) -> <<11,12,5>>;
            lookup(_,_,_) -> erlang:error(missing).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "wire_matrix.erl"));
        var ops = Body("lookup");
        if (ops.Count(op => Opcode(op) == BinaryMatch) != 3
            || !ops.Any(op => Opcode(op) == SelectValue && Items(op, "Operands").Any(item => Value(item) == 0x0b0c02))
            || ops.Count(op => Opcode(op) == SelectValue) != 4)
        {
            throw new InvalidOperationException(WrongMixedByteDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongLateModuleTail = "Preserve the dynamic target until the exact map update succeeds, and specialize only a proven singleton.";

    private static void VerifyLateModuleTail()
    {
        const string source = """
            -module(module_tail).
            -export([run/2, open/3]).
            run(K,Opts) -> closed(K,Opts,maps).
            closed(K,Opts,Mod) -> Mod:get(K,Opts#{alias:=Mod}).
            open(K,Opts,Mod) -> Mod:get(K,Opts#{alias:=Mod}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "module_tail.erl"));
        var closed = Body("closed");
        var open = Body("open");
        if (closed.Any(op => Opcode(op) is Allocate or TailDynamicApply)
            || !closed.Any(op => Opcode(op) == PutMapExact)
            || !open.Any(op => Opcode(op) == TailDynamicApply)
            || Array.FindIndex(open, op => Opcode(op) == PutMapExact) >= Array.FindIndex(open, op => Opcode(op) == Allocate)
            || !open.Any(op => Opcode(op) == PutMapExact))
        {
            throw new InvalidOperationException(WrongLateModuleTail);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDimensionColumns = "Check the receiver and tuple arity once, keeping the forwarded default distinct from an open entry.";

    private static void VerifyDimensionColumns()
    {
        const string source = """
            -module(window_fields).
            -export([measure/2,put/2]).
            -record(wx_ref,{ref,type,state=[]}).
            -define(env(),(case erlang:get(wx_env) of {wx_env,E,_,_} -> E; _ -> erlang:error({wx,unknown_env}) end)).
            -define(check(T),((T) =:= item orelse (T):parent_class(item))).
            measure(#wx_ref{type=T}=R,{A,B}=D) when is_integer(A),is_integer(B) ->
                ?check(T), wxe_util:queue_cmd(R,D,?env(),45);
            measure(#wx_ref{type=T}=R,{A,B,C,D}=S) when is_integer(A),is_integer(B),is_integer(C),is_integer(D) ->
                ?check(T), wxe_util:queue_cmd(R,S,?env(),46).
            put(R,{A,B,C,D}=S) when is_record(R,wx_ref),is_integer(A),is_integer(B),is_integer(C),is_integer(D) ->
                put(R,S,[]);
            put(#wx_ref{type=T}=R,{A,B}=S) when is_integer(A),is_integer(B) ->
                ?check(T), wxe_util:queue_cmd(R,S,?env(),47).
            put(_,_,[]) -> forwarded.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "window_fields.erl"));
        var ops = Body("measure");
        if (ops.Count(op => Opcode(op) == SelectTupleArity) != 1
            || ops.Count(op => Opcode(op) == IsInteger) != 6
            || !Body("put", 2).Any(op => Opcode(op) == TailLocalCall)
            || Body("put", 3).Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongDimensionColumns);
        }

        object[] Body(string name, int arity = 2)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && Convert.ToInt32(Property(item, "Arity")) == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCommandIndex = "Only forward through independent class fields and keep an open nil match fallible.";

    private static void VerifyCommandIndex()
    {
        const string source = """
            -module(command_index).
            -export([append/3,fresh/0,bound/1,guarded/1]).
            -record(wx_ref,{ref,type,state=[]}).
            -define(env(),(case erlang:get(wx_env) of {wx_env,E,_,_} -> E; _ -> erlang:error({wx,unknown_env}) end)).
            -define(check(T),((T) =:= item orelse (T):parent_class(item))).
            append(#wx_ref{type=T}=R,N,V) when is_integer(N),is_integer(V) ->
                ?check(T), wxe_util:queue_cmd(R,N,V,?env(),65),
                wxe_util:rec(65);
            append(#wx_ref{type=T}=R,N,Text) when is_integer(N),is_list(Text) orelse is_binary(Text) ->
                ?check(T), V=unicode:characters_to_binary(Text),
                wxe_util:queue_cmd(R,N,V,?env(),66),
                wxe_util:rec(66).
            fresh() ->
                Op=411,
                wxe_util:queue_cmd(?env(),Op),
                wxe_util:rec(Op).
            bound(E) ->
                Op=560,
                wxe_util:queue_cmd(E,?env(),Op),
                wxe_util:rec(Op).
            guarded([]) -> forwarded.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "command_index.erl"));
        var ops = Body("append");
        if (ops.Count(op => Opcode(op) == IsInteger) != 2
            || !ops.Any(op => Opcode(op) == IsBinary)
            || !ops.Any(op => Opcode(op) == IsList)
            || !Body("fresh").Any(op => Opcode(op) == TailExternalCallWithFrame)
            || !Body("guarded").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongCommandIndex);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReplyColumns = "Preserve the bound reference before removing a message and share identical direct replies.";

    private static void VerifyReplyColumns()
    {
        const string source = """
            -module(receive_columns).
            -export([rows/1, pairs/0, source/0, element_info/2, pending/2, direct/2, request/2]).
            rows(Input) ->
                [{a, ?MODULE:element_info(Input,a)},
                 {b, ?MODULE:element_info(Input,b)},
                 {c, ?MODULE:element_info(Input,c)}].
            element_info(X, K) -> {X,K}.
            source() -> {ok,[one,missing,skip,two]}.
            pairs() ->
                {ok,List} = ?MODULE:source(),
                [{X,Y} || X <- List, Y <- [catch read(X)], is_list(Y), not lists:member(omit,Y)].
            read(missing) -> error(missing);
            read(skip) -> [omit];
            read(X) -> [X].
            request(R, [_|_]) -> R;
            request(R, []) -> R.
            pending(Result,Flags) ->
                case ?MODULE:request(Result,[trace] ++ Flags) of
                    {no,old} -> {no,changed};
                    {no,X} -> {no,X};
                    {yes,open} -> ok;
                    {yes,ready} -> ok;
                    {yes,pending,Ref} ->
                        receive
                            {done,Ref,event,_,ready} -> ok;
                            {done,Ref,event,_,duplicate} -> {no,duplicate};
                            {aborted,Ref,event,_,stopped} -> {no,stopped};
                            {aborted,Ref,event,_,{failed,E}} -> {no,E}
                        end
                end.
            direct(Result,Flags) ->
                case ?MODULE:request(Result,Flags) of
                    {no,X} -> {no,X};
                    {yes,open} -> ok;
                    {yes,ready} -> ok;
                    {yes,pending,Ref} ->
                        receive
                            {done,Ref,event,_,ready} -> ok;
                            {done,Ref,event,_,duplicate} -> {no,duplicate};
                            {aborted,Ref,event,_,stopped} -> ok
                        end
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "receive_columns.erl"));
        var scan = Body("pending");
        if (scan.Count(op => Opcode(op) == RemoveMessage) != 4
            || scan.Count(op => Opcode(op) == LoopReceive) != 1
            || Body("direct").Count(op => Opcode(op) == RemoveMessage) != 2
            || !Body("rows").Any(op => Opcode(op) == Swap)
            || !Body("pairs").Any(op => Opcode(op) == TailLocalCallWithFrame))
        {
            throw new InvalidOperationException(WrongReplyColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCleanupValues = "Build the list with the current result before spilling it and keep cleanup inputs through the raise.";

    private static void VerifyCleanupValues()
    {
        const string source = """
            -module(cleanup_paths).
            -export([make/1,copy/1,check_args/2,apply_step/1,report/2,release/1]).
            make(X) ->
                A=?MODULE:copy(X),
                B=?MODULE:copy(b),
                try
                    C=?MODULE:copy(X),
                    ?MODULE:check_args(A,[{value,C}]),
                    ?MODULE:apply_step(A),
                    {B,{state,A,B,C,X}}
                catch
                    Kind:Reason:Trace ->
                        ?MODULE:report(caught,[Reason,Trace]),
                        ?MODULE:release(B),
                        ?MODULE:release(A),
                        erlang:raise(Kind,Reason,Trace)
                end.
            copy(X) -> X.
            check_args(X,[{value,X}]) -> ok.
            apply_step(fail) -> error(broken);
            apply_step(_) -> ok.
            report(Tag,[Reason,Trace]) -> put(log,[Tag,Reason,is_list(Trace)]).
            release(Item) -> put(log,[Item|get(log)]).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cleanup_paths.erl"));
        var build = Body("make");
        var firstTuple = build.First(op => Opcode(op) == PutTuple);
        var field = Items(firstTuple, "Operands").Last();
        if ((string)Property(field, "Kind") != "x" || Value(field) != 0
            || build.Count(op => Opcode(op) == TrimFrame) != 2
            || build.Count(op => Opcode(op) == BuildStacktrace) != 1
            || !build.Any(op => Opcode(op) == TryCase))
        {
            throw new InvalidOperationException(WrongCleanupValues);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRemainderEffects = "A failed remainder guard falls through while an expression keeps its exception and effect order.";

    private static void VerifyRemainderEffects()
    {
        const string source = """
            -module(remainder_effects).
            -export([effect/2,write_item/3,guarded/2,bad/1,repeat/2,project/2]).
            effect(A,B) ->
                case A rem 4 of
                    1 -> ?MODULE:write_item(B,A,1);
                    2 -> ?MODULE:write_item(B,A,2), ?MODULE:write_item(B,A,after_call);
                    _ -> ?MODULE:write_item(B,A,other)
                end.
            write_item(B,A,Tag) -> put(list,[{B,A,Tag}|get(list)]),Tag.
            guarded(A,B) when A rem 4 =:= 2 -> B;
            guarded(_,_) -> no.
            bad(B) -> [?MODULE:write_item(B,A,A) || A <- improper()].
            improper() -> [1|bad].
            repeat(B,L) -> [?MODULE:write_item(B,A,A) || {A,A} <- L],ok.
            project(B,L) -> [?MODULE:write_item(B,A,C) || {A,C} <- L],ok.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "remainder_effects.erl"));
        var arms = Body("effect");
        var guard = Body("guarded").Single(op => Opcode(op) == GcBifTwo);
        if (arms.Count(op => Opcode(op) == Swap) != 3
            || Value(Items(arms.Single(op => Opcode(op) == GcBifTwo), "Operands").First()) != 0
            || Value(Items(guard, "Operands").First()) == 0
            || !Body("-repeat/2-lc$^0/1-0-").Any(op => Opcode(op) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongRemainderEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPrefixTails = "A guard failure selects the longest valid prefix and the inserted argument dies on the protected call.";

    private static void VerifyPrefixTails()
    {
        const string source = """
            -module(prefix_tails).
            -export([send/3,strict/3,stage/2,apply/3]).
            send(A,B,C) when is_integer(A),is_integer(B),is_integer(C) -> pack(A,B,C,nil);
            send(A,B,C) when is_integer(A),is_integer(B) -> pack(A,B,nil,C);
            send(A,B,C) when is_integer(A) -> pack(A,nil,B,C);
            send(A,B,C) -> pack(nil,A,B,C).
            strict(A,B,C) when is_integer(A),is_binary(C) -> pack(A,B,C,nil);
            strict(A,B,C) when is_integer(A) -> pack(A,nil,B,C).
            pack(A,B,C,D) -> {A,B,C,D}.
            stage(X,Y) ->
                V=token(),
                try ?MODULE:apply(X,V,Y)
                catch error:closed -> ignored
                end.
            token() -> ticket.
            apply(closed,_,_) -> error(closed);
            apply(no,_,_) -> error(no);
            apply(A,B,C) -> {A,B,C}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "prefix_tails.erl"));
        if (Body("send").Count(op => Opcode(op) == IsInteger) != 3
            || Body("strict").Count(op => Opcode(op) == IsInteger) != 1
            || Body("strict").Count(op => Opcode(op) == IsBinary) != 1
            || !Body("stage").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("stage").Any(op => Opcode(op) == Raise))
        {
            throw new InvalidOperationException(WrongPrefixTails);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetryResult = "Keep a failure alive through lookup and preserve the shared success and rejection paths.";

    private static void VerifyRetryResult()
    {
        const string source = """
            -module(checked_retry).
            -export([run/0,load/2,select/0,query/1,candidates/2,report/2]).
            run() ->
                Root=?MODULE:query(root),
                File="test",
                Path=filename:join([Root,"bin",File]),
                Status=case ?MODULE:load(Path,initial) of
                    ready -> ready;
                    {failed,{missing,_}}=Previous ->
                        Type=case ?MODULE:select() of
                            {selected,_} -> "chosen";
                            _ -> ?MODULE:query(default)
                        end,
                        Dir=filename:join([Root,"bin",Type]),
                        Matches=?MODULE:candidates(filename:join([Dir,File ++ "*"]),flag),
                        case Matches of
                            [] -> Previous;
                            _ ->
                                Other=filename:join([Dir,File]),
                                ?MODULE:load(Other,retry)
                        end;
                    Rest -> Rest
                end,
                case Status of
                    ready -> success;
                    {failed,{Code,Detail}} ->
                        case ?MODULE:query(mode) of
                            silent -> success;
                            _ -> ?MODULE:report(issue,[Code,Detail]),Status
                        end
                end.
            load(Path,Key) -> put(Key,Path), get({reply,Key}).
            select() -> get(selection).
            query(Key) -> get(Key).
            candidates(Path,_) -> put(pattern,Path), get(files).
            report(Tag,Args) -> put(report,{Tag,Args}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_retry.erl"));
        var body = Body("run");
        if (!body.Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || body.Count(op => Opcode(op) == ExactNotEqualTest) != 3
            || !body.Any(op => Opcode(op) == CaseEnd && (string)Property(Items(op, "Operands").First(), "Kind") == "y"))
        {
            throw new InvalidOperationException(WrongRetryResult);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSavedResource = "Save only the second field and retain the selector call before substituting a constant result.";

    private static void VerifySavedResource()
    {
        const string source = """
            -module(resource_fields).
            -export([run/3,create/1,consume/2,close/1,name/1,dispatch/0,accept/2]).
            -record(state,{unused,input,extra,second}).
            run({message,_,{paint,_}},_,#state{input=I,second=J}) ->
                R=?MODULE:create(I),
                ?MODULE:consume(R,J),
                ?MODULE:close(R),
                done.
            create(I) -> {resource,I}.
            consume(R,J) -> put(seen,{R,J}).
            close(R) -> put(closed,R).
            name(main) -> base;
            name(secondary) -> list_to_atom(atom_to_list(base)++"_copy").
            dispatch() ->
                V=name(secondary),
                ?MODULE:accept({target,V},[V]).
            accept(K,List) -> {K,List}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "resource_fields.erl"));
        var run = Body("run");
        var dispatch = Body("dispatch");
        if (!run.Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !run.Any(op => Opcode(op) == TrimFrame)
            || !dispatch.Any(op => Opcode(op) == LocalCall)
            || dispatch.Any(op => Opcode(op) == PutTuple || Opcode(op) == PutList))
        {
            throw new InvalidOperationException(WrongSavedResource);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBufferOwnership = "A key projected from the first record stays live before the second test and the copy must precede updates.";

    private static void VerifyBufferOwnership()
    {
        const string source = """
            -module(ordered_buffer).
            -export([push/2,count/2,drop/3,add/4,read/3,valid/2]).
            -record(item,{key,stamp,id}).
            -record(buf,{callback,data,limit,check,order}).
            push({append,#item{key=K,stamp=T}=Old},#buf{callback=C,data=D,limit=M,check=P,order=Q}=S) ->
                Id={T,erlang:unique_integer([monotonic])},
                New=Old#item{id=Id},
                Next=case count(C,D) of
                    M ->
                        {_,Prev,Q1}=gb_trees:take_smallest(Q),
                        D1=drop(C,D,Prev),
                        Q2=gb_trees:insert(Id,K,Q1),
                        D2=add(C,D1,K,New),
                        S#buf{data=D2,order=Q2};
                    N when N>0 ->
                        {_,Prev,Q1}=gb_trees:take_smallest(Q),
                        V=read(C,D,Prev),
                        case valid(V,P) of
                            true ->
                                D2=add(C,D,K,New#item{stamp=T}),
                                S#buf{data=D2,order=gb_trees:insert(Id,K,Q)};
                            false ->
                                D1=drop(C,D,Prev),
                                D2=add(C,D1,K,New#item{stamp=T}),
                                S#buf{data=D2,order=gb_trees:insert(Id,K,Q1)}
                        end;
                    0 ->
                        D2=add(C,D,K,New#item{stamp=T}),
                        S#buf{data=D2,order=gb_trees:insert(Id,K,Q)}
                end,
                {done,Next}.
            count(_,D) -> length(D).
            drop(_,D,K) -> lists:keydelete(K,1,D).
            add(_,D,K,V) -> [{K,V}|D].
            read(_,D,K) -> lists:keyfind(K,1,D).
            valid(_,P) -> P.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "ordered_buffer.erl"));
        var body = Body("push");
        int allocate = Array.FindIndex(body, op => Opcode(op) == Allocate);
        if (allocate < 2 || Opcode(body[allocate - 1]) != IsTaggedTuple || Opcode(body[allocate - 2]) != GetTupleElement
            || body.Count(op => Opcode(op) == UpdateRecord) != 8
            || body.Count(op => Opcode(op) == CaseEnd) != 2)
        {
            throw new InvalidOperationException(WrongBufferOwnership);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClosureSlots = "Preserve the callback destination and the input in the presence of a constrained result.";

    private static void VerifyClosureSlots()
    {
        const string source = """
            -module(argument_slots).
            -export([single/1,pair/1,receiver/1,forward/1,relay/1,rewrite/1,tuple/1,atom/1,point/1,choose/1,constant/1,field/1]).
            single(L) -> lists:filter(fun({hidden,_})->false;(_)->true end,L).
            pair(M) -> maps:map(fun(first,_)->zero;(_,V)->V end,M).
            receiver(M) -> proxy:send(fun(first,_)->zero;(_,V)->V end,M).
            forward(L) -> proxy:send(fun({hidden,_})->false;(_)->true end,L).
            relay(M) -> proxy:send(fun(first)->zero;(V)->V end,M).
            rewrite(M) -> proxy:send(fun(first,V)->setelement(2,V,zero);(_,V)->V end,M).
            tuple(L) -> proxy:send(fun({a,_})->zero;(V)->V end,L).
            atom(L) -> proxy:send(fun(first)->false;(_)->true end,L).
            point(L) -> proxy:send(fun(first,_)->false;(_,_)->true end,L).
            choose(L) -> proxy:send(fun({a,_},_)->zero;(_,V)->V end,L).
            constant(L) -> proxy:send(fun(_)->true end,L).
            field(L) -> proxy:send(fun("x")->zero;(V)->V end,L).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "argument_slots.erl"));

        BigInteger Destination(string name) => Value(Items(Body(name).Single(op => Opcode(op) == MakeFun), "Operands").Skip(1).First());

        if (Destination("single") != 1 || Destination("forward") != 1 || Destination("point") != 1
            || Destination("pair") != 0 || Destination("relay") != 0 || Destination("tuple") != 0)
        {
            throw new InvalidOperationException(WrongClosureSlots);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReceiverSlots = "Reload the dying second argument before assigning its slot to a local result.";

    private static void VerifyReceiverSlots()
    {
        const string source = """
            -module(receiver_slots).
            -export([build/1]).
            -record(state,{original,root,child}).
            build(Config) ->
                Tag = proplists:get_value(name, Config),
                Root = lists:duplicate(2,Tag),
                Child = lists:duplicate(3,Tag),
                A = lists:duplicate(2,proplists:get_value(key,Config)),
                B = lists:duplicate(1,Tag),
                lists:append(B,A),
                lists:append(Child,B),
                {Root,#state{original=Config,root=Root,child=Child}}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "receiver_slots.erl"));
        if (Value(Items(Body("build").Single(op => Opcode(op) == Allocate), "Operands").First()) != 4)
        {
            throw new InvalidOperationException(WrongReceiverSlots);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCursorResume = "Only a closed continuation can resume the binary match. Preserve the two measured fallback edges.";

    private static void VerifyCursorResume()
    {
        const string source = """
            -module(prefix_cursor).
            -export([read/1,open/3]).
            read(<<C:2,F:1,K:5,0:1,N:7,D:N/binary,R/binary>>) when K < 31 -> {F,C bsl 16 bor K,D,R};
            read(<<C:2,1:1,K:5,1:1,0:7,R/binary>>) when K < 31 -> {2,C bsl 16 + K,R,<<>>};
            read(<<C:2,F:1,K:5,1:1,L:7,N:L/unit:8,D:N/binary,R/binary>>) when K < 31 -> {F,C bsl 16 bor K,D,R};
            read(<<C:2,F:1,31:5,0:1,K:7,0:1,N:7,D:N/binary,R/binary>>) -> {F,C bsl 16 bor K,D,R};
            read(<<C:2,1:1,31:5,0:1,K:7,1:1,0:7,R/binary>>) -> {2,C bsl 16 bor K,R,<<>>};
            read(<<C:2,F:1,31:5,0:1,K:7,1:1,L:7,N:L/unit:8,D:N/binary,R/binary>>) -> {F,C bsl 16 bor K,D,R};
            read(<<C:2,F:1,31:5,1:1,A:7,0:1,B:7,X/binary>>) ->
                K=A bsl 7 bor B,
                {N,T}=size_of(X),
                <<D:N/binary,R/binary>>=T,
                {F,C bsl 16 bor K,D,R};
            read(<<C:2,F:1,31:5,X/binary>>) ->
                {K,Y}=key(X),
                {N,T}=size_of(Y),
                <<D:N/binary,R/binary>>=T,
                {F,C bsl 16 bor K,D,R}.
            size_of(<<1:1,0:7,T/binary>>) -> {unknown,T};
            size_of(<<0:1,L:7,T/binary>>) -> {L,T};
            size_of(<<1:1,S:7,L:S/unit:8,T/binary>>) -> {L,T}.
            key(X) -> step(X,0,0).
            step(<<0:1,B:7,T/binary>>,N,A) when N<12 ->
                K=A bsl 7 bor B,
                {K,T};
            step(<<_:1,B:7,T/binary>>,N,A) when N<12 ->
                K=A bsl 7 bor B,
                step(T,N+1,K).
            open(<<0:1,B:7,T/binary>>,N,A) when N<12 ->
                K=A bsl 7 bor B,
                {K,T};
            open(<<_:1,B:7,T/binary>>,N,A) when N<12 ->
                K=A bsl 7 bor B,
                open(T,N+1,K).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "prefix_cursor.erl"));
        if (Body("step").Count(op => Opcode(op) == StartBinaryMatchKnown) != 1
            || Body("open").Any(op => Opcode(op) == StartBinaryMatchKnown)
            || Body("read").Count(op => Opcode(op) == BadMatch) != 2
            || Body("read").Count(op => Opcode(op) == GetBinaryInteger) != 2)
        {
            throw new InvalidOperationException(WrongCursorResume);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedMembers = "Preserve each missing member and the shared argument test on a rejected selector.";

    private static void VerifyCheckedMembers()
    {
        const string source = """
            -module(beam_checked_members).
            -export([raw/2, filtered/2, selected/3, shared/3]).

            raw(Items, Flags) ->
                S0 = unwrap(Items, Flags),
                [H|S1] = S0,
                A = {kept,H},
                [I|S2] = S1,
                B = convert(I, [2]),
                [J|S3] = S2,
                C = convert(J, [3]),
                case S3 of [] -> true; _ -> exit({trailing,S3}) end,
                Result = {row,A,B,C},
                Result.

            filtered(Items, Flags) ->
                S0 = unwrap(Items, Flags),
                {Version,S1} = case S0 of
                    [{5,Head}|Tail] -> {begin V = convert(Head,[]), name(V,[{named,7}]) end,Tail};
                    _ -> {absent,S0}
                end,
                [I|S2] = S1,
                A = convert(I, []),
                [J|S3] = S2,
                B = convert(J, []),
                {C,S4} = case S3 of
                    [K = {6,_}|Rest] -> {convert(K,[]),Rest};
                    [K = {8,_}|Rest] -> {convert(K,[]),Rest};
                    _ -> {absent,S3}
                end,
                {D,S5} = case S4 of
                    [{9,L}|Rest2] -> {convert(L,[]),Rest2};
                    _ -> {absent,S4}
                end,
                Clean = skip(S5,[]),
                case Clean of [] -> true; _ -> exit({trailing,Clean}) end,
                Result = {row,Version,A,B,C,D},
                Result.

            skip([], _) -> [];
            skip([{Key,_}|Tail]=All, Tags) ->
                case [X || X = Y <- Tags, Y =:= Key] of
                    [] -> skip(Tail, Tags);
                    _ -> All
                end.

            selected(data, Value, _) ->
                Prepared = input(Value),
                begin
                    Bin = bytes(Prepared, []),
                    Size = byte_size(Bin),
                    if 1 =< Size, Size =< 3 -> binary_to_list(Bin);
                       true -> exit(invalid_size)
                    end
                end;
            selected(other, _, _) -> exit(invalid_key).

            shared(data, Value, _) ->
                Prepared = input(Value),
                begin
                    Bin = bytes(Prepared, []),
                    Size = byte_size(Bin),
                    if Size =:= 2 -> binary_to_list(Bin);
                       true -> exit(invalid_size)
                    end
                end;
            shared(other, X, X) -> exit(invalid_key).

            input(X) -> X.
            bytes(X, _) -> list_to_binary(X).
            unwrap(X, _) -> X.
            name(7, _) -> named;
            name(X, _) -> X.
            convert(stop, _) -> exit(early);
            convert(X, _) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "beam_checked_members.erl"));
        if (Body("raw").Count(op => Opcode(op) == BadMatch) != 3
            || Body("filtered").Count(op => Opcode(op) == BadMatch) != 2
            || !Body("filtered").Any(op => Opcode(op) == SelectValue)
            || !Body("selected").Any(op => Opcode(op) == SelectValue)
            || Body("shared").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCheckedMembers);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOptionalLengths = "Numeric alternatives preserve the type of both length operands across a missing field.";

    private static void VerifyOptionalLengths()
    {
        const string source = """
            -module(optional_lengths).
            -export([encode/2]).
            encode(Row,Tags) ->
                {_,I,J,K,L}=Row,
                {X,A}=case I of none -> {<<>>,0}; _ -> enum(I,[{a,1},{b,2}],[1]) end,
                {Y,B}=encode_one(J,[]),
                {Z,C}=case K of none -> {<<>>,0}; _ -> encode_one(K,[2]) end,
                {W,D}=case L of none -> {<<>>,0}; _ -> encode_one(L,[]) end,
                Data=[X,Y,Z,W],
                Len=A+B+C+D,
                finish(Tags,Data,Len).
            enum(V,Names,_) -> {V,length(Names)}.
            encode_one(V,_) -> {V,byte_size(V)}.
            finish(Tags,Data,Len) -> {Tags,Data,Len}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "optional_lengths.erl"));
        var additions = Body("encode").Where(op => Opcode(op) == GcBifTwo).ToArray();
        if (additions.Length != 3 || additions.SelectMany(op => Items(op, "Operands").Skip(3).Take(2))
            .Any(input => input.GetType().GetProperty("TypeIndex")!.GetValue(input) is not int))
        {
            throw new InvalidOperationException(WrongOptionalLengths);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedEventFields = "Event selection must preserve the open record check and avoid allocating for a direct tail.";

    private static void VerifyNestedEventFields()
    {
        const string source = """
            -module(beam_event_columns).
            -record(box,{payload}).
            -export([relay/3, transition/3, version/1, unchecked/1, trusted/1, untrusted/1]).

            relay(arrive,_,State) -> {keep,State};
            relay(info,Event,State) -> pass(Event,relay,State);
            relay(Kind,Event,State) -> forward(relay,Kind,Event,State).

            transition(arrive,_,State) -> {keep,State};
            transition(info,Event,State) -> pass(Event,transition,State);
            transition({request,From},{replace,Payload},#box{payload=Map}=State) ->
                {next,active,State#box{payload = Map#{field=>Payload}},[{later,{request,From},repeat}]};
            transition(Kind,Event,State) -> forward(transition,Kind,Event,State).

            version(#{items := [_|_] = List}) -> singleton(List).
            singleton([Item]) -> case inspect(Item) of {7,8} -> accepted; _ -> ignored end;
            singleton(_) -> ignored.

            unchecked([Item]) -> case inspect(Item) of {7,8} -> accepted; _ -> ignored end;
            unchecked(_) -> ignored.

            trusted(#box{}=State) -> inner(State).
            inner(#box{payload=#{kind:=enabled,value:=Value}}) -> pair(self(),Value);
            inner(_) -> ignored.

            untrusted(#box{payload=#{kind:=enabled,value:=Value}}) -> pair(self(),Value);
            untrusted(_) -> ignored.

            pair(A,B) -> {A,B}.
            inspect(Item) -> Item.
            pass(Event,Action,State) -> {Event,Action,State}.
            forward(Action,Kind,Event,State) -> {Action,Kind,Event,State}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "beam_event_columns.erl"));
        if (!Body("relay").Any(op => Opcode(op) == SelectValue)
            || Body("relay").Any(op => Opcode(op) == Allocate)
            || Body("inner").Any(op => Opcode(op) == IsTaggedTuple)
            || !Body("untrusted").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongNestedEventFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTransferredProducts = "Only fresh outer and inner records may be updated in place. Both tails must resolve to the emitted entry.";

    private static void VerifyTransferredProducts()
    {
        const string source = """
            -module(transferred_products).
            -export([step/3,open/2]).
            -record(pair,{a,b}).
            -record(cfg,{fmt}).
            -record(cache,{version,stamp}).
            -record(row,{pair,cfg,cache,table}).
            step(arrive,_,State) -> {keep,State};
            step(info,Msg,State) -> pass(Msg,step,State);
            step(cast,{update,V},#row{cache=Old,table=T}=State) ->
                close(State#row{cache=Old#cache{version=next},table=T#{field=>V}},[]);
            step({request,From},{replace,V},#row{table=T}=State) ->
                {next,active,State#row{table=T#{field=>V}},[{later,{request,From},repeat}]};
            step(Kind,Msg,State) -> forward(step,Kind,Msg,State).
            close(#row{pair=#pair{a=A,b=B},cfg=#cfg{fmt=Fmt},cache=Old,table=T}=S,Extra) ->
                Start=initial(),
                Enc=pack(Start,Fmt),
                Clock=reset(),
                {Out,Changes}=combine(Enc,Fmt,T),
                send(A,B,Out),
                New=S#row{table=Changes,cache=Old#cache{stamp=Clock}},
                forward(done,ok,New,Extra).
            open(#row{pair=#pair{a=A,b=B},cfg=#cfg{fmt=Fmt},cache=Old,table=T}=S,Extra) ->
                Start=initial(),
                Enc=pack(Start,Fmt),
                Clock=reset(),
                {Out,Changes}=combine(Enc,Fmt,T),
                send(A,B,Out),
                New=S#row{table=Changes,cache=Old#cache{stamp=Clock}},
                forward(done,ok,New,Extra).
            pass(Event,Action,State) -> {Event,Action,State}.
            forward(Action,Kind,Event,State) -> {Action,Kind,Event,State}.
            initial() -> start.
            pack(X,F) -> {X,F}.
            reset() -> seen.
            combine(_,bad,_) -> error_result;
            combine(Enc,_,Table) -> {Enc,Table}.
            send(A,B,X) -> {A,B,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "transferred_products.erl"));
        var atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        var target = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "forward");
        int entry = (int)Property(target, "EntryLabel");

        bool UpdatesInPlace(object instruction) => Opcode(instruction) == UpdateRecord
            && atoms[(int)Value(Items(instruction, "Operands").First())] == "inplace";

        bool Forwards(object instruction) => Opcode(instruction) == TailLocalCallWithFrame
            && Value(Items(instruction, "Operands").ElementAt(1)) == entry;

        if (Body("close").Count(UpdatesInPlace) != 2 || Body("open").Any(UpdatesInPlace)
            || !Body("close").Any(Forwards) || !Body("open").Any(Forwards))
        {
            throw new InvalidOperationException(WrongTransferredProducts);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPartitionRows = "Partition heads must retain their complete value. Only a closed list alternative can omit the case failure.";

    private static void VerifyPartitionRows()
    {
        const string source = """
            -module(partition_rows).
            -export([split/3,other/3,chosen/1,checked/1,route/1,empty/1]).
            split([{code,_}=H|T],A,B) -> split(T,[H|A],B);
            split([H|T],A,B) ->
                case lists:member(H,[blue,red]) of
                    true -> split(T,[H|A],B);
                    false -> split(T,A,[H|B])
                end;
            split([],A,B) -> {A,lists:reverse(B)}.
            other([H|T],A,B) ->
                case lists:member(H,[blue,red]) of
                    true -> other(T,[H|A],B);
                    false -> other(T,[H|A],B)
                end;
            other([],A,B) -> {A,lists:reverse(B)}.
            chosen({entry,zulu,_}) -> true;
            chosen({entry,alpha,_}) -> true;
            chosen(_) -> false.
            checked({entry,zulu,z}) -> true;
            checked({entry,alpha,_}) -> true;
            checked(_) -> false.
            route(Input) ->
                {A,B}=split(Input,[],[]),
                case pairs(value,B) of
                    Items when is_list(Items) -> result(Items,A);
                    absent -> {none,[]}
                end.
            pairs(_,[]) -> absent;
            pairs(Key,Values) -> [{Key,Values}].
            result(X,Y) -> {X,Y}.
            empty(Input) ->
                {A,B}=split(Input,[],[]),
                case dynamic(value,B) of
                    Items when is_list(Items) -> result(Items,A);
                    absent -> {none,[]}
                end.
            dynamic(_,[]) -> absent;
            dynamic(_,[X|_]) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "partition_rows.erl"));
        if (!Body("chosen").Any(op => Opcode(op) == SelectValue)
            || !Body("split").Any(op => Opcode(op) == IsTaggedTuple)
            || Body("route").Any(op => Opcode(op) == CaseEnd)
            || !Body("empty").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongPartitionRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGroupedCursor = "Only a closed atom domain and a proved pair column can eliminate the alternative checks.";

    private static void VerifyGroupedCursor()
    {
        const string source = """
            -module(beam_grouped_cursor).
            -export([closed/1, open/1, step/1, unknown/1, projected/2, passthrough/2]).
            closed(X) -> case pick(X) of fast -> fast; slow -> flag(X) end.
            pick(true) -> fast;
            pick(_) -> slow.
            flag(X) -> X.

            open(X) -> case X of fast -> fast; slow -> flag(X) end.

            step(Items) -> walk([{Items,context}], lists:member(check, [check]), state).
            walk([{[],_}|Rest], B, S) -> walk(Rest, B, S);
            walk([{[H|T],A}|Rest], B, S) ->
                case decide(flag(H), B, S, A) of
                    abort -> abort;
                    _ -> walk([{T,A}|Rest], B, S)
                end;
            walk([], _, _) -> done.

            unknown(Candidates) -> scan(Candidates, true, state).
            scan([{[],_}|Rest], B, S) -> scan(Rest, B, S);
            scan([{[H|T],A}|Rest], B, S) ->
                case decide(flag(H), B, S, A) of
                    abort -> abort;
                    _ -> scan([{T,A}|Rest], B, S)
                end;
            scan([], _, _) -> done.

            decide(H, _, _, _) -> H.

            projected(X, Values) -> project(X, lists:member(skip, Values), a, Values).
            project(_, true, _, _) -> skipped;
            project(X, false, A, V) ->
                notify(ready, [X]),
                case build(X, [left, right | V]) of
                    T when is_tuple(T), element(1, T) == ok ->
                        consume(element(2,T), A, V);
                    _ -> rejected
                end.

            passthrough(X, V) ->
                case build(X, V) of
                    {ok, _} -> ok;
                    Other -> Other
                end.

            notify(_, _) -> ok.
            build(X, _) -> X.
            consume(P, A, V) -> {P,A,V}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "beam_grouped_cursor.erl"));
        if (Body("closed").Any(op => Opcode(op) == CaseEnd)
            || !Body("open").Any(op => Opcode(op) == CaseEnd)
            || Body("walk").Any(op => Opcode(op) == TestArity)
            || !Body("scan").Any(op => Opcode(op) == TestArity)
            || !Body("passthrough").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongGroupedCursor);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSharedTransfer = "Merge equal destinations without removing the integer gap or the unknown and repeated argument checks.";

    private static void VerifySharedTransfer()
    {
        const string source = """
            -module(transfer_probe).
            -export([closed/1, exported/2, uneven/1]).

            closed(A) -> loop([A], 0).
            loop([a|R], _) -> loop(R, 1);
            loop([b|R], _) -> loop(R, 2);
            loop([c|R], _) -> loop(R, 3);
            loop(L, S) -> route(S, L).

            route(0=S, L) -> keep(S,L);
            route(1=S, L) -> other(S,L);
            route(3=S, L) -> keep(S,L);
            route(S, _) -> erlang:error({unexpected,{state,S}}).

            exported(0=S, L) -> keep(S,L);
            exported(1=S, L) -> other(S,L);
            exported(3=S, L) -> keep(S,L);
            exported(S, _) -> erlang:error({unexpected,{state,S}}).

            uneven(L) -> duplicate(0, L, L).
            duplicate(0=S, L, L) -> same(S,L,L);
            duplicate(0=S, A, B) -> same(S,A,B);
            duplicate(_, _, _) -> none.
            same(S,L,L) -> {same,S,L};
            same(_,_,_) -> different.

            keep(S,L) -> {keep,S,L}.
            other(S,L) -> {other,S,L}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "transfer_probe.erl"));
        if (!Body("route").Any(op => Opcode(op) == SelectValue)
            || Body("duplicate").Count(op => Opcode(op) == ExactEqualTest) < 2
            || !Body("exported").Any(op => Opcode(op) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongSharedTransfer);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReachableStack = "Preserve local fun references, remove unreferenced private calls, and retain both rejection edges for open stacks.";

    private static void VerifyReachableStack()
    {
        const string source = """
            -module(beam_reachable_stack).
            -export([keep/0, walk/1, try_value/1, entry/2]).
            keep() -> fun reached/1.
            reached(X) -> {ok,X}.
            dropped() -> unused(42).
            unused(X) -> erlang:error({absent,X}).
            walk(X) -> read(element(1,X),X).
            read(_,Tuple) -> element(2,Tuple).
            try_value(Tuple) -> try element(2,Tuple) catch _:_ -> none end.
            entry(State,Values) -> step(any,action,State,Values,first,second,last).
            step(_,Tag,States,Stack,T,Ts,Extra) ->
                [_|Rest]=States,
                New=begin [A,B|Tail]=Stack, [begin [B|A] end|Tail] end,
                resume(hd(Rest),Tag,Rest,New,T,Ts,Extra).
            resume(S,Tag,Rest,Stack,T,Ts,Extra) -> {S,Tag,Rest,Stack,T,Ts,Extra}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "beam_reachable_stack.erl"));
        var functions = Items(code, "Functions").Select(item => (string)Property(item, "Name")).ToHashSet();

        if (!functions.Contains("reached") || functions.Contains("dropped") || functions.Contains("unused")
            || Body("step").Count(op => Opcode(op) == BadMatch) != 2
            || Body("step").Count(op => Opcode(op) == BifOne) < 1)
        {
            throw new InvalidOperationException(WrongReachableStack);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongInlineDepth = "Retain equal-weight and second-level calls and expand only the smaller first-level target.";

    private static void VerifyInlineDepth()
    {
        const string source = """
            -module(explicit_depth).
            -export([run/1, wide/1, deep/1, keep/0]).
            -compile({inline,[{relay,1},{leaf,1},{bigger,1},{outer,1},{middle,1},{inner,1}]}).
            run(X) -> relay(X).
            relay(X) -> leaf(X).
            leaf(X) -> {kept,X}.
            wide(X) -> bigger(X).
            bigger(X) -> {result,leaf(X)}.
            deep(X) -> outer(X).
            outer(X) -> {nested,two,middle(X)}.
            middle(X) -> {one,inner(X)}.
            inner(X) -> {inner,X}.
            keep() -> fun leaf/1.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "explicit_depth.erl"));
        if (!Body("run").Any(op => Opcode(op) == TailLocalCall)
            || Body("wide").Count(op => Opcode(op) == PutTuple) != 2
            || Body("wide").Any(op => Opcode(op) == LocalCall)
            || Body("deep").Count(op => Opcode(op) == LocalCall) != 1
            || Body("inner").Count(op => Opcode(op) == Return) != 1)
        {
            throw new InvalidOperationException(WrongInlineDepth);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedAppend = "Initialize a writable seed only for a private accumulator and keep the empty return after the nil test.";

    private static void VerifyProtectedAppend()
    {
        const string source = """
            -module(checked_append).
            -export([pack/1]).
            pack(Items) ->
                try fill(<<>>,Items) of
                    Output when is_bitstring(Output) -> {done,Output}
                catch
                    throw:skip -> {saved,Items}
                end.
            fill(B,[{chunk,V,S,U,K}|T]) ->
                Val = read(V),
                Size = read(S),
                Unit = read(U),
                Kind = read(K),
                if is_integer(Val), Unit =:= 1, Kind =:= byte -> ok;
                   true -> throw(skip)
                end,
                if 0 =< Size, Size =< 8, T =:= [] -> <<B/binary,Val:Size>>;
                   Size =:= 8 -> fill(<<B/binary,Val:8>>,T);
                   true -> throw(skip)
                end;
            fill(B,[]) -> B.
            read({value,X}) -> X;
            read(explode) -> error(broken);
            read(_) -> throw(skip).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_append.erl"));
        var body = Body("fill");
        var publicInput = source.Replace("-export([pack/1]).", "-export([pack/1,fill/2]).", StringComparison.Ordinal);

        if (Body("pack").Count(op => Opcode(op) == InitializeWritableBinary) != 1
            || body.Count(op => Opcode(op) == CreateBinary) != 2
            || body.Count(op => Opcode(op) == Return) != 2
            || body.Count(op => Opcode(op) == IsNil) != 2)
        {
            throw new InvalidOperationException(WrongProtectedAppend);
        }

        code = Code(CodeGeneration.CompileBeamModule(publicInput, "checked_append.erl"));
        if (Body("pack").Any(op => Opcode(op) == InitializeWritableBinary))
        {
            throw new InvalidOperationException(WrongProtectedAppend);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMovedInputTail = "Keep the final input and the prior result live across the two list trims.";

    private static void VerifyMovedInputTail()
    {
        const string source = """
            -module(mapped_tail).
            -export([parts/1, alias/1]).
            parts({K,Line,Data}) ->
                case string:tokens(Data, ",") of
                    [A,B,C,D] ->
                        P = tagged({K,Line,A},1,9),
                        Q = tagged({K,Line,B},2,8),
                        R = tagged({K,Line,C},3,7),
                        S = tagged({K,Line,D},4,6),
                        [P,Q,R,S];
                    _ -> fail(Line,{malformed,Data})
                end.
            alias({K,Line,Data}=Whole) ->
                case string:tokens(Data, ",") of
                    [A,B,C,D] ->
                        P = tagged({K,Line,A},1,9),
                        Q = tagged({K,Line,B},2,8),
                        R = tagged({K,Line,C},3,7),
                        S = tagged({K,Line,D},4,6),
                        [P,Q,R,S];
                    _ -> retain(Whole)
                end.
            tagged({K,Line,Part},Min,Max) -> {Part,K,Line,Min,Max}.
            fail(Line,What) -> {Line,What}.
            retain(X) -> {other,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mapped_tail.erl"));
        var body = Body("parts");
        if (body.Count(op => Opcode(op) == TrimFrame) != 2
            || body.Count(op => Opcode(op) == PutList) != 4
            || Body("alias").Count(op => Opcode(op) == PutList) != 4)
        {
            throw new InvalidOperationException(WrongMovedInputTail);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSharedPrefixLeaves = "Share equivalent suffix returns, preserve short prefixes and check an untrusted record before selecting fields.";

    private static void VerifySharedPrefixLeaves()
    {
        const string source = """
            -module(prefix_tests).
            -export([lookup/1, flags/2, check/1]).
            -record(job,{pair,one=none,two=none}).
            lookup(T) ->
                case T of
                    {key,_, "go"} -> next;
                    {key,_, "goto"} -> next;
                    {key,_, "hx"} -> stop;
                    {key,_, "halt"} -> stop;
                    {key,_, "hy"} -> wait;
                    {key,L,S} -> fail(L,{wrong,S})
                end.
            flags({K,{_,_,Text}},V) ->
                R = #job{pair={K,V}},
                case Text of
                    [97,98|_] -> R#job{one=set};
                    [99,100,97,98|_] -> R#job{one=set,two=set};
                    [99,100|_] -> R#job{two=set};
                    _ -> R
                end.
            check(#job{one=A,two=B}=R) when A =/= none andalso B =/= none -> R;
            check(R) -> fail(0,{missing,R}).
            fail(L,What) -> {L,What}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "prefix_tests.erl"));
        if (Body("lookup").Count(op => Opcode(op) == SelectValue) != 2
            || Body("lookup").Count(op => Opcode(op) == ExactNotEqualTest) != 1
            || Body("flags").Count(op => Opcode(op) == UpdateRecord) != 3
            || !Body("check").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongSharedPrefixLeaves);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReturningRanges = "Require bounds on every normal exit before annotating the result of a call.";

    private static void VerifyReturningRanges()
    {
        const string source = """
            -module(checked_limits).
            -export([read/1, loose/1]).
            read(T) ->
                {_,Line,Text}=T,
                case Text of
                    "a" -> 7;
                    "b" -> 99;
                    Input ->
                        R = bound(Input,1,5),
                        if R =/= 2 andalso R =/= 4 -> R;
                           true -> fail(Line,{reserved,R})
                        end
                end.
            loose(T) ->
                {_,Line,Text}=T,
                case Text of
                    "a" -> 7;
                    "b" -> 99;
                    Input ->
                        R = unknown(Input,1,5),
                        if R =/= 2 andalso R =/= 4 -> R;
                           true -> fail(Line,{reserved,R})
                        end
                end.
            bound(Input,Min,Max) ->
                case Input of
                    Val when is_integer(Val) ->
                        if is_integer(Min) andalso Val >= Min ->
                            if is_integer(Max) andalso Val =< Max -> Val;
                               Max =:= infinity -> Val;
                               true -> fail(0,{large,Val,Max})
                            end;
                           true -> fail(0,{small,Val,Min})
                        end;
                    _ -> fail(0,invalid)
                end.
            unknown(X,_,_) -> X.
            fail(L,R) -> throw({L,R}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_limits.erl"));
        if (Body("read").Count(op => Opcode(op) == SelectValue) != 2
            || Body("loose").Count(op => Opcode(op) == ExactNotEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongReturningRanges);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetainedUpdateInput = "Keep the empty replacement when an earlier caller may supply a different field and preserve its old record.";

    private static void VerifyRetainedUpdateInput()
    {
        const string source = """
            -module(retained_state).
            -export([pair/2, fixed/0]).
            -record(slot,{flag=empty,items=none}).
            pair(Value,Items) ->
                R = #slot{flag=Value,items=original},
                {R,clear(R,Items)}.
            fixed() -> clear(#slot{flag=set},[]).
            clear(R,L) when R#slot.flag =:= empty andalso L =:= [] -> absent;
            clear(R,[]) -> R#slot{items=none};
            clear(R,L) -> R#slot{items=L}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "retained_state.erl"));
        if (Body("clear").Count(op => Opcode(op) == UpdateRecord) != 2)
        {
            throw new InvalidOperationException(WrongRetainedUpdateInput);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongForwardedReference = "A local function reference requires a heap reservation before construction. External references remain literal.";

    private static void VerifyForwardedReference()
    {
        const string source = """
            -module(forwarded_ref).
            -export([walk/1, other/1, wrap/1, unsafe/1, open/1, direct/1, render/1]).
            walk(List) -> lists:map(fun pair/1, List).
            render(List) -> lists:map(fun text/1, List).
            text(X) -> io_lib:format("~p",[X]).
            pair(X) -> {value,X}.
            other(List) -> lists:map(fun erlang:is_integer/1,List).
            wrap(List) when is_list(List) ->
                F=fun(X) -> classify(List,X) end,
                F.
            classify([],X) -> {empty,X};
            classify(Else,X) -> {Else,X}.
            unsafe(List) when is_list(List) ->
                F=fun(List) -> choose(List) end,
                F.
            open(List) when is_list(List) ->
                F=fun() -> choose(List) end,
                F.
            direct(X) -> choose(X).
            choose([]) -> empty;
            choose(X) -> {other,X}.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "forwarded_ref.erl"));
        var walk = Body("walk");
        int heap = Array.FindIndex(walk, op => Opcode(op) == TestHeap);
        if (heap < 0 || Array.FindIndex(walk, op => Opcode(op) == MakeFun) <= heap
            || !walk.Any(op => Opcode(op) == Swap)
            || Body("render").Any(op => Opcode(op) == Swap)
            || !Body("render").Any(op => Opcode(op) == MakeFun)
            || Body("other").Any(op => Opcode(op) == MakeFun)
            || !Body("choose").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongForwardedReference);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongAppliedQueries = "Only the ordered query may trim after preserving its receiver and before converting the last argument.";

    private static void VerifyAppliedQueries()
    {
        const string source = """
            -module(applied_queries).
            -export([query/3, finish/3, resolve/3]).
            query(A,B,C) ->
                {Target,Data}=lookup(B,A),
                Target:finish(A,Data,convert(C)).
            resolve(A,B,C) ->
                {Target,Data}=lookup(B,A),
                Target:finish(Data,A,convert(C)).
            lookup(B,_A) -> B.
            convert(C) -> {converted,C}.
            finish(A,B,C) -> {A,B,C}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "applied_queries.erl"));
        if (Body("query").Count(op => Opcode(op) == TrimFrame) != 1
            || Body("resolve").Any(op => Opcode(op) == TrimFrame)
            || !Body("query").Any(op => Opcode(op) == TailDynamicApply))
        {
            throw new InvalidOperationException(WrongAppliedQueries);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMapContinuation = "A short circuit must lift both list branches and preserve the predicate closure.";

    private static void VerifyMapContinuation()
    {
        const string source = """
            -module(map_continuation).
            -export([process/2, guarded/2]).
            process(Arg,Items) ->
                case is_map_key(a,Arg) andalso lists:all(fun(X)->is_integer(X) end, Items) of
                    true -> [X+1 || X <- Items];
                    false -> [Y || {ok,Y} <- Items]
                end.
            guarded(Arg,Items) when is_map_key(a,Arg) -> [V || {ok,V} <- Items];
            guarded(_,_) -> none.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "map_continuation.erl"));
        if (Body("process").Count(op => Opcode(op) == TailLocalCallWithFrame) != 2
            || !Body("process").Any(op => Opcode(op) == MakeFun)
            || !Body("guarded").Any(op => Opcode(op) == TailLocalCall))
        {
            throw new InvalidOperationException(WrongMapContinuation);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongForwardedLimit = "Only a wrapper with one proven incoming limit may replace its last argument by that limit.";

    private static void VerifyForwardedLimit()
    {
        const string source = """
            -module(forwarded_limit).
            -export([single/2,short/2,long/2]).
            single(A,B) -> start(A,B,5).
            short(A,B) -> run(A,B,3).
            long(A,B) -> run(A,B,7).
            start(A,B,Limit) -> loop(A,B,1,Limit).
            run(A,B,Limit) -> loop(A,B,1,Limit).
            loop(A,B,N,Max) ->
                case test(A,B) of
                    {retry,yes} when N<Max ->
                        save(2*N),
                        loop(A,B,N+1,Max);
                    Other -> Other
                end.
            test(repeat,_) -> {retry,yes};
            test(_,B) -> B.
            save(X) -> put(attempt,X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "forwarded_limit.erl"));
        var constant = Items(Body("start").First(op => Opcode(op) == Move), "Operands").First();
        var variable = Items(Body("run").First(op => Opcode(op) == Move), "Operands").First();
        if (Value(constant) != 5 || (string)Property(variable, "Kind") != "x" || Value(variable) != 2)
        {
            throw new InvalidOperationException(WrongForwardedLimit);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongKeyEffectArgument = "The side effect result must be replaced by the literal passed to the continuation.";

    private static void VerifyKeyEffectArgument()
    {
        const string source = """
            -module(key_effect).
            -export([eval/1]).
            eval(M) when is_map_key(stop,M) -> erase_flag(flag), done(ok);
            eval(M) ->
                M1=case is_map_key(a,M) andalso lists:all(fun(X)->is_integer(X) end,maps:get(a,M)) of
                    true -> M#{b=>1};
                    false -> M
                end,
                case maps:get(t,M1,none) of
                    x -> {x,M1};
                    y -> {y,M1};
                    _ -> {z,M1}
                end.
            erase_flag(Key) -> erlang:erase(Key).
            done(X) -> {done,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "key_effect.erl"));
        var body = Body("eval");
        int tail = Array.FindIndex(body, op => Opcode(op) == TailLocalCallWithFrame);
        if (tail < 1 || Opcode(body[tail - 1]) != Move || !CopiesToX0(body[tail - 1], "atom"))
        {
            throw new InvalidOperationException(WrongKeyEffectArgument);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTypedPrefixColumns = "Only a closed set of tagged pairs may bypass arity checks. Preserve distinct case failure values.";

    private static void VerifyTypedPrefixColumns()
    {
        const string source = """
            -module(typed_prefixes).
            -export([plain/2, field/3, loose/2]).
            plain(Kind,Key) when is_atom(Kind) -> choose(Kind,Key).
            field(Tag,Name,Key) when is_atom(Tag) -> choose({Tag,Name},Key).
            choose(item,K) ->
                case K of "ab" -> [0,1]; "ac" -> [0,2]; "d" -> [0,3] end;
            choose({detail,Name},K) ->
                case Name of
                    "ab" -> case K of "abc" -> [0,1]; "a" -> [0,2] end;
                    "b" -> case K of "at" -> [0,3]; "ax" -> [0,4] end
                end;
            choose({info,Name},K) ->
                case Name of "b" -> case K of "c" -> [0,1] end end.
            loose({a,X},Y) -> case X of "x" -> case Y of "a" -> ok end end;
            loose({b,X},Y) -> case X of "y" -> case Y of "b" -> no end end;
            loose(c,Y) -> case Y of "c" -> got end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "typed_prefixes.erl"));
        var closed = Body("choose");
        if (closed.Any(op => Opcode(op) is TestArity or Allocate)
            || !Body("loose").Any(op => Opcode(op) == TestArity)
            || closed.Count(op => Opcode(op) == CaseEnd) != 6)
        {
            throw new InvalidOperationException(WrongTypedPrefixColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongKeyColumns = "Prefix tests must distinguish the empty key. Nested selection must keep separate failure exits.";

    private static void VerifyKeyColumns()
    {
        const string source = """
            -module(key_columns).
            -export([read/1, pair/1]).
            read(X) -> case X of "ax" -> a; "ay" -> b; "b" -> c; "" -> d end.
            pair(X) ->
                [A,B]=X,
                case A of
                    1 -> case B of 1 -> a; 2 -> b end;
                    2 -> case B of 1 -> z end
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "key_columns.erl"));
        if (Body("read").Count(op => Opcode(op) == SelectValue) != 2
            || Body("pair").Count(op => Opcode(op) == CaseEnd) != 3)
        {
            throw new InvalidOperationException(WrongKeyColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedStreamRows = "Carry only live row fields and retain the bound fallback comparison.";

    private static void VerifyCheckedStreamRows()
    {
        const string source = """
            -module(stream_rows).
            -export([row/2, enums/2, choice/2, sizes/2, strict/2, shared/2, suffix/2]).
            row(Input,Opts) ->
                Items = read(Input,Opts),
                [H|T] = Items,
                First = begin
                    N = size_of(H,[]),
                    if 1 =< N, N =< 4 -> N; true -> exit({too,large}) end
                end,
                {Value,More} = case T of
                    [{9,V}|Tail] -> {read(V,[]),Tail};
                    _ -> {missing,T}
                end,
                [Last|Rest] = More,
                End = read(Last,[]),
                case Rest of [] -> true; _ -> exit({extra,Rest}) end,
                Result = {line,First,Value,End},
                Result.
            enums(Input,Opts) ->
                Items = read(Input,Opts),
                {Field,After} = case Items of
                    [{7,V}|Tail] ->
                        {case size_of(V,[]) of 0 -> empty; 1 -> one; Other -> {size,Other} end,Tail};
                    _ -> {absent,Items}
                end,
                [H|T] = After,
                Last = read(H,[]),
                case T of [] -> true; _ -> true end,
                Out = {fields,Field,Last},
                Out.
            choice(Input,Opts) ->
                Items = read(Input,Opts),
                case (case Items of [X] -> X; _ -> Items end) of
                    {1,V} -> {count,case size_of(V,[]) of 0 -> empty; 1 -> one; K -> {size,K} end};
                    {3,V} -> {raw,read(V,[])};
                    Key -> {unknown,keep(Key)}
                end.
            sizes(Input,Opts) ->
                Items = read(Input,Opts),
                [H|T] = Items,
                First = read(H,[]),
                [V|Rest] = T,
                Last = begin
                    N = size_of(V,[]),
                    if 0 =< N, N =< 2 -> N; true -> exit({bad,size}) end
                end,
                case Rest of [] -> true; _ -> true end,
                Out = {sizes,First,Last},
                Out.
            strict(Input,Opts) ->
                Items = read(Input,Opts),
                [H|T] = Items,
                Value = case size_of(H,[]) of 0 -> empty; 1 -> single; X -> exit({size,X}) end,
                case T of [] -> true; _ -> exit({extra,T}) end,
                Out = {value,Value},
                Out.
            shared(Input,Opts) ->
                Items = read(Input,Opts),
                [H|T] = Items,
                Value = case size_of(H,[]) of 0 -> empty; 1 -> single; Opts -> {size,Opts} end,
                case T of [] -> true; _ -> true end,
                Out = {value,Value},
                Out.
            read(V,_) -> V.
            size_of(V,_) -> byte_size(V).
            keep(V) -> V.

            suffix(Input,Opts) ->
                Items = read(Input,Opts),
                [H|T] = Items,
                Code = case size_of(H,[]) of 0 -> empty; 1 -> one; K -> exit({bad,K}) end,
                {Value,Rest} = case T of
                    [{7,V}|Tail] ->
                        {begin N = size_of(V,[]), if 1 =< N, N =< 3 -> N; true -> exit({bad,width}) end end,Tail};
                    _ -> {missing,T}
                end,
                case Rest of [] -> true; _ -> true end,
                Out = {value,Code,Value},
                Out.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "stream_rows.erl"));
        if (!Body("row").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("enums").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("choice").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("strict").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("suffix").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("sizes").Any(op => Opcode(op) == TrimFrame)
            || Body("choice").Count(op => Opcode(op) == SelectValue) != 2
            || Body("shared").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCheckedStreamRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedPairFields = "Keep the cursor and previously encoded fields across nested pair calls.";

    private static void VerifyNestedPairFields()
    {
        const string source = """
            -module(pair_fields).
            -export([pick/2, fields/2, counted/1, masked/2, later/1, front/2, plain/2, kept/2, nested/2, choices/2, guarded/2, final_code/2]).
            pick(V,T) ->
                {B,N} = case element(1,V) of
                    raw -> leaf(element(2,V), []);
                    mapped -> case element(2,V) of
                        a -> pack([],a,1);
                        b -> pack([],b,2);
                        E -> exit({bad,{enum,E}})
                    end;
                    K -> exit({bad,{key,K}})
                end,
                pack(T,B,N).
            pack(T,B,N) -> {{T,B},N}.
            leaf(X,_) -> {X,1}.
            table(S,X,M,T) -> {{S,X,M,T},1}.
            fields(V,T) ->
                {_,X,Y,Z} = V,
                {B1,N1} = case X of
                    none -> {[],0};
                    _ -> case X of
                        a -> pack([],a,1);
                        b -> pack([],b,2);
                        E -> exit({bad,{enum,E}})
                    end
                end,
                {B2,N2} = case Y of
                    none -> {[],0};
                    _ -> table([],Y,[{key,1}],[t])
                end,
                {B3,N3} = leaf(Z,[]),
                Bytes = [B1,B2,B3],
                Len = N1+N2+N3,
                pack(T,Bytes,Len).
            counted(Xs) -> fold_codes(Xs,[],0).
            fold_codes([],A,N) -> {lists:reverse(A),N};
            fold_codes([H|R],A,N) ->
                {B,L} = case H of
                    a -> pack([],a,1);
                    b -> pack([],b,2);
                    E -> exit({bad,{enum,E}})
                end,
                fold_codes(R,[B|A],N+L).
            masked(V,T) -> table([],V,[{key,1}],T).
            later(A) ->
                _ = table(element(1,A),element(2,A),element(3,A),element(4,A)),
                _ = leaf([last],element(6,A)),
                ok.
            pass(X,_) -> X.
            width(X,_) -> byte_size(X).
            front(V,T) ->
                S = pass(V,T),
                {A,U} = case S of
                    [H|R] when is_binary(H) -> {{header,H},R};
                    _ -> {none,S}
                end,
                [P|L] = U, B = pass(P,[]),
                case L of [] -> true; _ -> exit({bad,{extra,L}}) end,
                Out = {msg,A,B}, Out.
            choices(V,T) ->
                S = pass(V,T),
                case (case S of [H] -> H; _ -> S end) of
                    {1,A} -> {one,pass(A,[])};
                    {2,A} -> {two,{chunk,pass(A,[])}};
                    E -> exit({bad,{key,E}})
                end.
            guarded(V,T) ->
                {_,X,Y} = V,
                {A,NA} = case X of
                    none -> {[],0};
                    _ -> table([],Y,[{key,1}],[])
                end,
                {B,NB} = leaf(Y,[]),
                Bytes = [A,B],
                Len = NA+NB,
                pack(T,Bytes,Len).
            plain(V,T) ->
                S = pass(V,T),
                [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
                [P|U] = R, B = {box,P},
                [Q|L] = U, C = {payload,Q},
                case L of [] -> true; _ -> true end,
                Out = {row,A,B,C}, Out.
            kept(V,T) ->
                S = pass(V,T),
                [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
                [P|U] = R, B = pass(P,[]),
                [Q|L] = U, C = {payload,Q},
                case L of [] -> true; _ -> true end,
                Out = {row,A,B,C}, Out.
            nested(V,T) ->
                S = pass(V,T),
                [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
                [P|L] = R, B = {box,pass(P,[])},
                case L of [] -> true; _ -> true end,
                Out = {row,A,B}, Out.
            final_code(V,T) ->
                {_,X,Y,Z} = V,
                {B1,N1} = leaf(X,[]),
                {B2,N2} = leaf(Y,[]),
                {B3,N3} = case Z of
                    a -> pack([],a,1);
                    b -> pack([],b,2);
                    E -> exit({bad,{enum,E}})
                end,
                Bytes = [B1,B2,B3],
                Len = N1+N2+N3,
                pack(T,Bytes,Len).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_fields.erl"));
        if (!Body("fields").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("pick").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("fold_codes").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("front").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("choices").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("plain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("nested").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("nested").Any(op => Opcode(op) == TrimFrame)
            || !Body("later").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongNestedPairFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongColumnDispatch = "Keep the protected call frame and dispatch closures outside the map frame.";

    private static void VerifyColumnDispatch()
    {
        const string source = """
            -module(directive_rows).
            -export([column_a/1, column_b/1, column_c/1, column_map/2, column_codes/1, column_capture/2]).
            column_a(Data) -> column_unpack(a,Data,read).
            column_b(Data) -> column_unpack(b,Data,read).
            column_c(Data) -> column_unpack(c,Data,read).
            column_unpack(Kind,Data,Option) ->
                {Item,_Tail} = column_read(Option,Data),
                try {ok,column_apply(Kind,Item)}
                catch
                    Class:Exception:Stack when Class =:= error; Class =:= exit ->
                        case Exception of
                            {bad,{input,Reason}} -> {bad,{input,{Reason,Stack}}};
                            Reason -> {bad,{input,{Reason,Stack}}}
                        end
                end.
            column_read(read,[H|T]) -> {H,T};
            column_read(read,[]) -> missing.
            column_apply(a,V) -> column_tag(V);
            column_apply(b,V) -> column_exit(V);
            column_apply(c,V) -> column_throw(V).
            column_tag(V) -> {found,V}.
            column_exit(V) -> exit({bad,{input,V}}).
            column_throw(V) -> throw(V).
            column_map(wrap,Data) ->
                case Data of
                    L when is_list(L) -> column_rows(lists:map(fun(X) -> {item,X} end,L),[]);
                    _ -> [One] = column_rows([Data],[]), One
                end;
            column_map(zip,Data) ->
                case Data of
                    L when is_list(L) -> column_rows(lists:map(fun(X) -> {zip,X} end,L),[]);
                    _ -> [One] = column_rows([Data],[]), One
                end;
            column_map(box,Data) ->
                case Data of
                    L when is_list(L) -> column_rows(lists:map(fun(X) -> {box,X} end,L),[]);
                    _ -> [One] = column_rows([Data],[]), One
                end;
            column_map(raw,D) -> column_rows(D,[]);
            column_map(repeat,D) -> column_rows(D,twice).
            column_rows([double],[]) -> [first,second];
            column_rows(L,[]) -> L;
            column_rows(L,twice) -> [L,L].
            column_capture(wrap,Data) ->
                case Data of
                    L when is_list(L) -> column_rows(lists:map(fun(X) -> {Data,X} end,L),[]);
                    _ -> [One] = column_rows([Data],[]), One
                end;
            column_capture(raw,D) -> column_rows(D,[]);
            column_capture(repeat,D) -> column_rows(D,twice).
            column_codes(Data) ->
                [case column_code(V,[]) of 1 -> first; 3 -> third; 9 -> last; N -> {other,N} end || V <- Data].
            column_code(<<N:8>>,[]) -> N.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "directive_rows.erl"));
        if (!Body("column_unpack").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("column_unpack").Any(op => Opcode(op) == TestArity)
            || Body("column_map").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongColumnDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPackedListSteps = "Preserve only live bit packing, counting and padding operands across calls.";

    private static void VerifyPackedListSteps()
    {
        const string source = """
            -module(bit_groups).
            -export([packet/4, nibble/1, loose/1]).
            packet(C,B,D,T) when is_bitstring(B) ->
                K = (8 - (bit_size(B) band 7)) band 7,
                P = {K,<<B/bitstring,0:K>>},
                bounded(C,P,D,T);
            packet(C,P={K,B},D,T) when is_integer(K), is_binary(B) -> bounded(C,P,D,T);
            packet(C,[H|R],D,T) when is_atom(H) -> indexed(C,[H|R],D,T);
            packet(C,[{at,N}|R],D,T) -> indexed(C,[{at,N}|R],D,T);
            packet(C,[H|R],D,T) when is_integer(H) -> raw(C,[H|R],D,T);
            packet(_,0,_,T) -> stamp(T,<<42>>,1);
            packet(_,[],_,T) -> stamp(T,<<42>>,1);
            packet(C,N,D,T) when is_integer(N) ->
                V = digits(N),
                raw(C,V,D,T).
            digits(0) -> [];
            digits(N) when is_integer(N), N >= 0 -> [N band 3 | digits(N bsr 2)].
            loose(0) -> [];
            loose(N) when is_integer(N), N >= 0 -> [N band 3 | loose(N bsr 2)].
            raw(C,V,D,T) -> {C,V,D,T}.
            stamp(T,V,N) -> {T,V,N}.
            bounded(C,{K,B},_,T) ->
                case C of
                    [] -> scrub(T,K,B);
                    {_,Max} ->
                        W = byte_size(B)*8-K,
                        if W > Max -> exit({size,{{actual,W},{max,Max}}});
                           true -> scrub(T,K,B)
                        end;
                    Fixed ->
                        case byte_size(B)*8-K of
                            L when L =< Fixed -> scrub(T,K,B);
                            L -> exit({size,{{actual,L},{limit,Fixed}}})
                        end
                end.
            scrub(T,K,B) ->
                case K of
                    0 when byte_size(B) =:= 0 -> stamp(T,<<42>>,1);
                    0 -> Out = <<K,B/binary>>, stamp(T,Out,byte_size(Out));
                    Shift ->
                        N = byte_size(B)-1,
                        <<Prefix:N/binary,Last>> = B,
                        stamp(T,[K,binary_to_list(Prefix)++[(Last bsr Shift) bsl Shift]],1+byte_size(B))
                end.
            marked(0,[],_) -> [];
            marked(0,_,_) -> exit(outside);
            marked(N,[I|Ps],I) -> [1|marked(N-1,Ps,I+1)];
            marked(N,[H|Ps],I) -> [0|marked(N-1,[H|Ps],I+1)];
            marked(N,[],I) -> [0|marked(N-1,[],I+1)].
            indexed(C,[H|R],D,T) ->
                Ps = offsets([H|R],D,[]),
                N = case C of [] -> lists:max(Ps)+1; {_,Upper} -> Upper; Size -> Size end,
                Ds = marked(N,Ps,0),
                {L,Unused,Payload} = nibble(Ds),
                stamp(T,[Unused|Payload],L+1).
            offsets([],_,A) -> lists:sort(A);
            offsets([{at,I}|R],D,A) -> offsets(R,D,[I|A]);
            offsets([H|R],D,A) -> offsets(R,D,[maps:get(H,D)|A]).
            nibble([A,B,C,D|R]) ->
                V = (A bsl 3) bor (B bsl 2) bor (C bsl 1) bor D,
                batch(R,[V],1);
            nibble(R) ->
                {Unused,V} = partial(R,3,0),
                {1,Unused,[V]}.
            batch([A,B,C,D|R],Acc,N) ->
                V = (A bsl 3) bor (B bsl 2) bor (C bsl 1) bor D,
                batch(R,[Acc,V],N+1);
            batch([],Acc,N) -> {N,0,Acc};
            batch(R,Acc,N) ->
                {Unused,V} = partial(R,3,0),
                {N+1,Unused,[Acc,V]}.
            partial([],N,A) -> {N+1,A};
            partial([H|R],N,A) -> partial(R,N-1,(H bsl N) bor A).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "bit_groups.erl"));
        if (!Body("packet").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("digits").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("scrub").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("indexed").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("batch").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("marked").Count(op => Opcode(op) == Allocate) != 3
            || Body("bounded").Any(op => Opcode(op) == Allocate)
            || !Body("scrub").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongPackedListSteps);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOpenColumnShapes = "Keep separate dispatch and fallback edges for column tags, widths and improper tails.";

    private static void VerifyOpenColumnShapes()
    {
        const string source = """
            -module(open_columns).
            -export([chunk/2]).
            chunk(Options,B) -> chunk_read(Options,B).
            chunk_header(<<0:1,F:1,K:6,N:8,V:N/binary,T/binary>>) -> {F,K,V,T};
            chunk_header(<<1:1,K:7,V/binary>>) -> {2,K,V,<<>>}.
            chunk_plain(B) ->
                {F,K,V,T} = chunk_header(B),
                case F of
                    1 -> {{K,chunk_parts(V)},T};
                    0 -> {{K,V},T};
                    2 -> {L,R} = chunk_more(V,[]), {{K,L},R}
                end.
            chunk_parts(V) -> [V].
            chunk_more(<<0,0,T/binary>>,A) -> {lists:reverse(A),T};
            chunk_more(B,A) -> {H,T} = chunk_plain(B), chunk_more(T,[H|A]).
            chunk_read([{one,K}],B) ->
                case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,[],T); _ -> missing end;
            chunk_read([{one,K,D}],B) ->
                case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,D,T); _ -> missing end;
            chunk_read([{two,K,D}],B) ->
                case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,D,T); _ -> missing end;
            chunk_read([{choose,K}],B) ->
                case chunk_header(B) of {_F,K,V,T} -> {{K,V},T}; _ -> missing end;
            chunk_read([{choose,K}|R],B) ->
                case chunk_header(B) of {_F,K,V,T} -> {{K,chunk_parts(V)},T}; _ -> chunk_read(R,B) end;
            chunk_read([{req,D}],B) -> {F,K,V,T} = chunk_header(B), chunk_form(F,K,V,D,T);
            chunk_read([req|R],B) -> {F,K,V,T} = chunk_header(B), chunk_form(F,K,V,R,T);
            chunk_read([],B) -> chunk_plain(B).
            chunk_form(_F=2,K,V,D,_) -> {L,T} = chunk_indef(D,V,[]), {{K,L},T};
            chunk_form(1,K,V,[D],T) when is_list(D) -> {{K,chunk_items(D,V)},T};
            chunk_form(1,K,V,D,T) -> {{K,chunk_items(D,V)},T};
            chunk_form(0,K,V,_D,T) -> {{K,V},T}.
            chunk_indef(_D,<<0,0,T/binary>>,A) -> {lists:reverse(A),T};
            chunk_indef([H|D],B,A) ->
                case chunk_read([H],B) of
                    {V,T} -> chunk_indef(D,T,[V|A]);
                    missing -> chunk_indef(D,B,A)
                end.
            chunk_items([D=[L]],B) when is_list(L) -> chunk_items(D,B);
            chunk_items(_D,<<>>) -> [];
            chunk_items([req|R],B) -> {H,T} = chunk_plain(B), [H|chunk_items(R,T)];
            chunk_items([{A,_}|_]=D,B) when A =:= raw; A =:= sub; A =:= parts ->
                {_F,K,V,T} = chunk_header(B),
                case chunk_find(K,D) of
                    {raw,_} -> N = byte_size(B) - byte_size(T), <<X:N/binary,T/binary>> = B, X;
                    {sub,R} -> {X,T} = chunk_read(R,V), {K,X};
                    {parts,_} -> [{K,chunk_parts(V)}];
                    absent -> {X,_} = chunk_plain(B), X
                end;
            chunk_items([H|R],B) ->
                case chunk_read([H],B) of
                    {X,T} -> [X|chunk_items(R,T)];
                    missing -> chunk_items(R,B)
                end;
            chunk_items([],B) -> {X,T} = chunk_plain(B), [X|chunk_items([],T)].
            chunk_find(K,[{A,K}|R]) -> {A,R};
            chunk_find(K,[D]) when is_list(D) -> chunk_find(K,D);
            chunk_find(K,[_H|R]) -> chunk_find(K,R);
            chunk_find(_,[]) -> absent.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "open_columns.erl"));
        if (!Body("chunk_indef").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("chunk_items").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("chunk_form").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("chunk_read").Count(op => Opcode(op) == SelectValue) != 2
            || Body("chunk_form").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongOpenColumnShapes);
        }

        // The fourth projection is no longer a binary on every successful return.
        const string aligned = "{2,K,V,<<>>}";
        const string unaligned = "{2,K,V,<<1:1>>}";
        string changed = source.Replace(aligned, unaligned, StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "open_columns.erl"));
        if (Body("chunk_read").Count(op => Opcode(op) == SelectValue) == 2
            && Body("chunk_read").Count(op => Opcode(op) == TrimFrame) == 1)
        {
            throw new InvalidOperationException(WrongOpenColumnShapes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTransformedFields = "Project after the last guard, retain shared sources and reuse slots only after their last read.";

    private static void VerifyTransformedFields()
    {
        const string source = """
            -module(row_projection).
            -export([pair/2, copy/2, saved/2, trans/2, guarded/2, closed/2, repeated/2, early/2, middle/2, both/2, single/2, prefix/2, last/2, values/2]).
            -record(pair,{first,last}).
            -record(row,{a,b,c,d,tag=blank}).
            pair(#pair{first=A,last=B},S) -> #pair{first=op(A,S),last=op(B,S)}.
            copy(#row{a=A,b=B,c=C,d=D},S) -> #row{a=op(A,S),b=op(B,S),c=op(C,S),d=op(D,S)}.
            saved(#row{a=A,b=B,c=C,d=D},S) ->
                Fourth = op(D,S),
                #row{a=op(A,S),b=op(B,S),c=op(C,S),d=Fourth}.
            trans(#row{a=A,b=B,c=C,d=D},S) ->
                #row{a=op(A,S),b=op(B,S),c=op(C,S),d=use(D,S,A)}.
            guarded(#pair{first=A,last=B},S) when is_list(B) -> #pair{first=op(A,S),last=op(B,S)}.
            closed(Input,S) when is_record(Input,row) ->
                #row{a=A,b=B,c=C,d=D}=Input,
                R1=op(A,S),R2=op(B,S),R3=op(C,S),R4=op(D,S),
                #row{a=R1,b=R2,c=R3,d=R4}.
            repeated(#pair{first=A,last=A},S) -> #pair{first=op(A,S),last=op(A,S)}.
            op({bad,Why},_) -> exit(Why);
            op(V,S) -> {S,V}.
            use(D,S,A) -> {D,S,A}.
            early(#row{a=A,b=B,c=C,d=D},S) ->
                Kind = case C of closed -> closed; open -> open; locked -> locked end,
                #row{a=op(A,S),b=op(B,S),c=Kind,d=op(D,S)}.
            middle(#row{a=A,b=B,c=C,d=D},S) ->
                #row{a=op(A,S),b=use(B,S,A),c=op(C,S),d=op(D,S)}.
            both(#row{a=A,b=B,c=C,d=D},S) ->
                Kind = case C of closed -> closed; open -> open; locked -> locked end,
                #row{a=op(A,S),b=op(B,S),c=Kind,d=none}.
            single(#pair{last=B},S) -> #pair{last=op(B,S)}.
            prefix(#row{a=A,b=B,c=C,d=D},S) ->
                X = op(A,S),
                Y = case B of none -> none; _ -> op(B,S) end,
                Z = case C of here -> here; there -> there; missing -> missing end,
                W = case D of none -> none; _ -> op(D,S) end,
                #row{a=X,b=Y,c=Z,d=W}.
            last(#pair{first=A,last=B},S) ->
                #pair{first=op(A,S),last=use(B,[],S)}.
            values({K,V},S) ->
                case K of start -> {start,op(V,S)}; done -> {done,constant(V,S)} end.
            constant(_,_) -> ok.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "row_projection.erl"));
        if (!Body("closed").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("last").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("early").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("both").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("middle").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("guarded").Any(op => Opcode(op) == Swap)
            || !Body("both").Any(op => Opcode(op) == SelectValue)
            || !Body("prefix").Any(op => Opcode(op) == SelectValue)
            || !Body("values").Any(op => Opcode(op) == SelectValue)
            || !Body("middle").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongTransformedFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCapturedAlternatives = "Retain the callback environment through dynamic calls and keep separate failure paths for tagged alternatives.";

    private static void VerifyCapturedAlternatives()
    {
        const string source = """
            -module(captured_calls).
            -export([go/3, outgoing/3, incoming/3, route/2, block/2, boxed/2, pair/3, loose/2, qualified/2, wrapped/2, nonempty/2, relay/2]).
            -record(cfg,{mode,adapter,options}).
            go(V,Mode,Opts) ->
                case Opts of
                    [same] -> V;
                    [check] -> C = #cfg{mode=inspect}, run(V,C);
                    [] -> C = #cfg{mode=Mode,adapter=?MODULE,options=default}, run(V,C);
                    [{use,{Mod,Arg}}] when is_atom(Mod) ->
                        C = #cfg{mode=Mode,adapter=Mod,options=Arg}, run(V,C)
                end.
            run(V,S) ->
                F = fun(X) -> check(X,S) end,
                convert(key,V,S,F).
            convert(K,V,S,F) ->
                case S#cfg.mode of
                    inspect -> V;
                    send -> M = S#cfg.adapter, Opts = S#cfg.options,
                            A = M:outgoing(Opts,K,V), verify(A,F);
                    read -> B = verify(V,F), M = S#cfg.adapter, Opts = S#cfg.options,
                            M:incoming(Opts,K,B)
                end.
            verify(V,F) -> F(V).
            outgoing(_,_,stop) -> exit(out);
            outgoing(A,K,V) -> {sent,A,K,V}.
            incoming(A,K,V) -> {got,A,K,V}.
            check(stop,_) -> error(rejected);
            check(X,_) -> {checked,X}.
            route({row,K,V},S) ->
                F = fun(X) -> check(X,S) end,
                {row,via(kind,K,S,F),check(V,S)}.
            via(T,K,_,F) -> {T,F(K)}.
            pair({pair,X,Y,Z},K,S) ->
                F = fun(V) -> check(V,S) end,
                R = via({tag,K},Y,S,F),
                {pair,check(X,S),R,check(Z,S)}.
            block({block,[X,Y,Z],P},S) ->
                {block,[check(X,S),check(Y,S),check(Z,S)],check(P,S)}.
            boxed({box,X,P},S) ->
                B = {box,check(X,S),check(P,S)},
                {value,R} = unpack(key,{box,B},S,final), R.
            unpack(key,_,bad,final) -> nope;
            unpack(key,{box,B},_,final) -> {value,B}.
            outside(K,V,S,T) -> {K,V,S,T}.
            loose(V,S) when S#cfg.mode =/= inspect -> outside(k,V,S,raw);
            loose({left,X,Y},_) -> {left,X,Y};
            loose({right,X,Y},S) -> {right,check(X,S),check(Y,S)}.
            qualified({item,K,V},S) ->
                ok,
                F = fun(X) -> check(X,S) end,
                A = via(kind,K,S,F),
                ok,
                B = case V of none -> none; _ -> check(V,S) end,
                {item,A,B}.
            wrapped({item,K,V},S) ->
                A = case K of none -> none; _ -> check(K,S) end,
                B = case V of
                    none -> none;
                    {one,U} -> {one,check(U,S)};
                    {all,L} -> Ds = [check(X,S) || X <- L], {all,Ds}
                end,
                {item,A,B}.
            nonempty(L,S) when is_list(L) andalso length(L) > 0 ->
                [check(X,S) || X <- L];
            nonempty(none,_) -> none.
            relay(V,S) -> retained(V,S,4,12).
            retained(V,_S,L,H) -> bounds(V,L,H), V.
            bounds(V,L,H) when V >= L, V =< H -> ok;
            bounds(V,L,H) -> error({bounds,V,L,H}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "captured_calls.erl"));
        if (!Body("block").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("boxed").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("wrapped").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("wrapped").Any(op => Opcode(op) == SelectValue)
            || !Body("go").Any(op => Opcode(op) == SelectValue)
            || !Body("qualified").Any(op => Opcode(op) == TrimFrame)
            || Body("nonempty").Any(op => Opcode(op) == Allocate)
            || Body("loose").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCapturedAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMappedInputColumns = "Keep nested list helpers distinct and check open input domains.";

    private static void VerifyMappedInputColumns()
    {
        const string source = """
            -module(column_inputs).
            -export([copy_rows/2, attach/3, checked_rows/2, checked_id/2, bounded_id/1, nonempty/1, id_or_token/2, tagged_row/2, plain_row/2]).
            copy_rows(Rows,_Options) when is_list(Rows) ->
                [[Item || Item <- Row] || Row <- Rows].
            attach(Rows,Env,Key) -> [add_key(Item,Key,Env) || Item <- Rows].
            add_key(Item,Key,Env) -> {Item,Key,Env}.
            checked_rows(Rows,Env) when is_list(Rows) andalso length(Rows) > 0 ->
                [add_env(Item,Env) || Item <- Rows];
            checked_rows(skip,_) -> [].
            add_env(Item,Env) -> {Item,Env}.
            checked_id(Value,Limit) -> check_external(Value,none,Limit,8).
            check_external(Value,_,Low,High) -> external_bounds(Value,Low,High), Value.
            external_bounds(X,Low,High) when X >= Low, X =< High -> true.
            bounded_id(Value) -> check_number(Value,none,0,7).
            check_number(Value,_,Low,High) -> bounds(Value,Low,High), Value.
            nonempty(Rows) -> check_rows(Rows,none).
            check_rows(Rows,_) when is_list(Rows) -> bounds(length(Rows),1,any), Rows.
            bounds(X,A,B) ->
                if is_integer(X) ->
                    if is_integer(A) andalso X >= A ->
                        if is_integer(B) andalso X =< B -> X;
                           B =:= any -> X;
                           true -> erlang:error({limit,{above,X,B}})
                        end;
                       true -> erlang:error({limit,{below,X,A}})
                    end;
                   true -> erlang:error({limit,{invalid,X}})
                end.
            id_or_token(X,_) ->
                case X of
                    first -> first;
                    second -> second;
                    Y when is_integer(Y) -> Y
                end.
            tagged_row(X,Env) ->
                Action = fun({row,Y}) -> add_key(Y,Env,fixed) end,
                relay(tag,{row,X},Env,Action).
            plain_row(X,Env) ->
                Action = fun(Y) -> add_env(Y,Env) end,
                relay(plain,X,Env,Action).
            relay(_,X,skip,_) -> invoke(X,unchanged);
            relay(_,X,_,F) -> invoke(X,F).
            invoke(X,unchanged) -> X;
            invoke(X,F) when is_function(F) -> F(X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "column_inputs.erl"));
        if (Body("copy_rows").Any(op => Opcode(op) == Allocate)
            || Body("-tagged_row/2-fun-0-").Any(op => Opcode(op) == Allocate)
            || !Body("check_external").Any(op => Opcode(op) == Allocate)
            || !Body("id_or_token").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongMappedInputColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOptionalProducts = "Dispatch disjoint atoms together while preserving exact tuple and argument tests.";

    private static void VerifyOptionalProducts()
    {
        const string source = """
            -module(optional_fields).
            -export([pairs/2, ordered/2, modes/2, box/2, row/2, compact/2, one/2, checked/2, bundle/2, named/2, whole/2, aliases/2, alternative/2]).
            -record(boxed, {value}).
            -record(cells, {first,choice,rest}).
            -record(compact, {left,right}).
            pairs(skip,_) -> skip;
            pairs({Tag,V},S) ->
                R = case Tag of
                    one -> cv(V,S);
                    many when is_list(V) andalso V =/= [] -> [cv(X,S) || X <- V]
                end,
                {Tag,R}.
            ordered({Tag,V},S) ->
                R = case Tag of
                    many when is_list(V) -> [cv(X,S) || X <- V];
                    many -> cv(V,S)
                end,
                {Tag,R}.
            modes(skip = T,_) -> T;
            modes(V,_) -> case V of green -> green; red -> red; blue -> blue end.
            box(skip,_) -> skip;
            box({fixed,V},_) ->
                U = case V of a -> a; b -> b; c -> c end,
                {fixed,U};
            box({value,V},S) ->
                U = cv(V,S),
                {value,U}.
            row(skip,_) -> skip;
            row(#cells{first=A,choice=B,rest=C},S) ->
                X = case A of none -> none; _ -> cv(A,S,1,5) end,
                Y = case B of none -> none; true -> true; false -> false end,
                Z = case C of none -> none; _ -> [cv(T,S) || T <- C] end,
                #cells{first=X,choice=Y,rest=Z}.
            compact(skip,_) -> skip;
            compact({compact,P},S) ->
                case cut(P,[]) of
                    [A,B] -> X = cv(A,S,1,9), Y = cv(number(B),S), #compact{left=X,right=Y}
                end;
            compact(#compact{left=A,right=B},S) ->
                X = cv(A,S,1,9), Y = cv(B,S),
                P = wrap(joined(k,[X,Y])),
                {compact,P}.
            joined(K,[X,Y]) -> {K,X,Y}.
            wrap(P) -> P.
            number(B) -> B+1.
            cut(P,_) -> P.
            cv(V,S) -> {V,S}.
            cv(V,S,A,B) -> {V,S,A,B}.
            one(skip,_) -> skip;
            one(#boxed{value=X},S) -> #boxed{value=cv(X,S)}.
            checked(#boxed{value=X},S) ->
                Y = case X of stop -> stop; _ -> cv(X,S) end,
                #boxed{value=Y}.
            bundle({single,A,B},S) ->
                Y = case B of stop -> stop; _ -> cv(B,S) end,
                {single,cv(A,S),Y}.
            named({pair,A,B},S) ->
                X = case A of stop -> stop; _ -> cv(A,S) end,
                Y = case B of stop -> stop; _ -> cv(B,S) end,
                {pair,X,Y}.
            whole({Tag,X},S) ->
                case Tag of
                    old -> {old,constant(X,S)};
                    new -> {new,cv(X,S)}
                end.
            constant(_,_) -> retired.
            aliases({x,nil}=T,_) -> T;
            aliases({y,nil}=T,_) -> T;
            aliases({z=K,V},S) -> {K,cv(V,S)}.
            alternative({x,nil}=T,_) -> T;
            alternative({x=K,V},S) -> {K,cv(V,S)};
            alternative({y,nil}=T,_) -> T.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "optional_fields.erl"));
        if (!Body("aliases").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("checked").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("named").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("aliases").Any(op => Opcode(op) == SelectValue)
            || !Body("modes").Any(op => Opcode(op) == SelectValue)
            || Body("box").Count(op => Opcode(op) == SelectValue) != 2
            || !Body("row").Any(op => Opcode(op) == SelectValue)
            || !Body("whole").Any(op => Opcode(op) == SelectValue)
            || Body("compact").Count(op => Opcode(op) == TrimFrame) != 3)
        {
            throw new InvalidOperationException(WrongOptionalProducts);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedPairFold = "Prove the pair result before extracting fields and retain the original row across a conditional call.";

    private static void VerifyProjectedPairFold()
    {
        const string source = """
            -module(projected_rows).
            -export([projected/2, guarded_field/2, combined_fields/2, seeded_rows/2]).
            -record(option,{mode}).
            -record(row,{first,second,last = none}).
            -record(pair,{left,right}).
            projected(L,M) -> collect_rows(L,[],#option{mode=M}).
            collect_rows([],A,_) -> lists:reverse(A);
            collect_rows([H|T],A,S) ->
                case map_row(H,S) of
                    {_,skip} when S#option.mode =:= reject -> error({rejected,H});
                    {_,skip} when S#option.mode =:= pass -> collect_rows(T,A,S);
                    {_,skip} -> collect_rows(T,A,S);
                    Mapped -> collect_rows(T,[Mapped|A],S)
                end.
            map_row({Key,Value},State) ->
                Output = case Key of
                    omit -> skip;
                    one -> {State,Value};
                    many -> [Item || Item <- Value]
                end,
                {Key,Output}.
            tagged(fail,_) -> error(failed);
            tagged(X,S) -> {S,X}.
            guarded_field(#row{first=X},S) ->
                R = case X of none -> none; _ -> tagged(X,S) end,
                #row{first=R}.
            combined_fields(#row{first=X,second=Y,last=Z},S) ->
                R = case Z of none -> none; _ -> [tagged(Item,S) || Item <- Z] end,
                #row{first=tagged(X,S),second=tagged(Y,S),last=R}.
            seeded_rows(#pair{left=X,right=Y},S) ->
                ok,
                #pair{left=[tagged(Item,S) || Item <- X],right=attach_rows(Y,[],S)}.
            attach_rows([],A,_) -> lists:reverse(A);
            attach_rows([H|T],A,S) -> attach_rows(T,[tagged(H,S)|A],S).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projected_rows.erl"));
        if (!Body("collect_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("guarded_field").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("combined_fields").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("seeded_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("collect_rows").Any(op => Opcode(op) == TestArity)
            || !Body("combined_fields").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongProjectedPairFold);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMapValueIntervals = "Keep a completed map across a nested call and require closed inputs before skipping checks.";

    private static void VerifyMapValueIntervals()
    {
        const string source = """
            -module(map_intervals).
            -export([format/2, report/2, open/3, nested/2, keep/2, before/2, fail/2]).
            format(F,A) -> deliver(event,#{kind=>{a,b},format=>F,args=>A},meta(info)).
            report(T,R) -> deliver(urgent,#{kind=>{x,y},report=>R},meta(urgent,T)).
            nested(T,K) -> meta(T,K).
            meta(T) -> meta(T,none).
            meta(T,K) -> enter(T,K,#{callback=>fun callback/1}).
            enter(T,none,M) -> M#{key=>#{tag=>T}};
            enter(T,K,M) -> done(T,K,M#{key=>#{tag=>T,type=>K}}).
            open(T,none,M) -> M#{key=>#{tag=>T}};
            open(T,K,M) -> done(T,K,M#{key=>#{tag=>T,type=>K}}).
            done(_,_,M) -> M.
            deliver(A,B,C) -> {A,B,C}.
            callback(A) -> {ok,A}.
            keep(X,Y) -> deliver(X,#{data=>X},meta(Y)).
            before(X,Y) -> deliver(event,meta(X),#{data=>Y}).
            fail(X,Y) -> deliver(event,#{data=>check(X)},check(Y)).
            check({bad,E}) -> error(E);
            check(V) -> V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "map_intervals.erl"));
        if (!Body("format").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("report").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("enter").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !Body("open").Any(op => Opcode(op) == IsMap))
        {
            throw new InvalidOperationException(WrongMapValueIntervals);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMapResultPaths = "Share tested tags while retaining the map on the paths that need it.";

    private static void VerifyMapResultPaths()
    {
        const string source = """
            -module(warning_rows).
            -export([route/2, dispatch/3, choose/0, cap/0, apply_cap/1, fetch/3, cutoff/2, metadata/1, accept/4, rebound/1]).
            route(red,push) -> red;
            route(red,pull) -> erase_red;
            route(blue,push) -> blue_push;
            route(blue,pull) -> blue_pull;
            route(_,Tag) -> Tag.

            dispatch(active,K,V) ->
                case ?MODULE:choose() of
                    skip -> {K,V};
                    T -> {route(T,K),combine(T,V)}
                end;
            dispatch(_,K,V) -> {K,V}.
            choose() -> get(dispatch_mode).
            combine(T,V) -> {T,V}.

            fetch(_,_,_) -> get(depth_setting).
            cap() ->
                case ?MODULE:fetch(group,cap,none) of
                    N when is_integer(N) -> max(4,N);
                    none -> none
                end.
            apply_cap(V) ->
                case cap() of
                    none -> V;
                    N -> ?MODULE:cutoff(V,N)
                end.
            cutoff(V,N) -> {V,N}.

            kind(broken) -> invalid;
            kind(V) -> is_list(V).
            metadata(X) ->
                {L,R} = case kind(X) of
                    true -> {X,[]};
                    false -> {default,[X]}
                end,
                Info = #{value=>X,source=>recorded},
                ?MODULE:accept(event,L,R,#{payload=>Info,context=>[X]}).
            accept(T,L,R,Map) -> {T,L,R,Map}.
            rebound(X) ->
                {L,L} = case kind(X) of
                    true -> {X,[]};
                    false -> {default,[X]}
                end,
                Info = #{value=>X,source=>recorded},
                ?MODULE:accept(event,L,L,#{payload=>Info,context=>[X]}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "warning_rows.erl"));
        if (!Body("cap").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("metadata").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("route").Count(op => Opcode(op) == SelectValue) != 3
            || !Body("metadata").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongMapResultPaths);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedMapCallbacks = "The unchecked callback must retain its frame and exception continuation.";

    private static void VerifyCheckedMapCallbacks()
    {
        const string source = """
            -module(probe_rows).
            -export([add_row/1, drop_row/1, drop_raw/1, init_row/0, take_row/1, inspect_row/1, flip_row/1, fetch/1, remember/2, forward/3, check/2]).
            fetch(K) -> get(K).
            remember(K,V) -> put(K,V).
            forward(K,Name,Tag) -> put(phase,{Name,Tag}), get(K).
            check(K,X) -> put(K,X), get(confirm).

            add_row(#{key:=blue}=Conf) ->
                case init_row() of ready -> {ready,Conf}; Other -> Other end.
            drop_row(#{key:=blue}) -> finish(), ready.
            finish() ->
                case get(running) of absent -> ready; _ -> erase(running), ready end.
            drop_raw(#{key:=blue}) -> unverified(), ready.
            unverified() -> get(confirm).

            init_row() ->
                case ?MODULE:fetch(running) of
                    absent ->
                        C = #{key=>blue,args=>{blue,go,[]}},
                        case ?MODULE:check(definition,C) of
                            {found,X} -> ready = ?MODULE:remember(recorded,X);
                            Other -> Other
                        end;
                    _ -> ready
                end.
            take_row(Key) when is_atom(Key) ->
                case ?MODULE:fetch(running) of
                    P when is_pid(P) ->
                        Old = ?MODULE:forward(reply,Key,[]),
                        case ?MODULE:fetch(pending) of
                            [] -> _ = ?MODULE:remember(finished,yes), done;
                            _ -> done
                        end,
                        Old;
                    _ -> idle
                end.

            keys() -> get(keys).
            insert_row(Key,Value) -> {Key,Value}.
            inspect_row({add,Value}) ->
                case lists:member(named,keys()) of
                    true -> {error,present};
                    _ -> insert_row(named,Value)
                end;
            inspect_row(remove) ->
                case ?MODULE:fetch(running) of
                    P when is_pid(P) ->
                        case ?MODULE:forward(reply,x,remove) of
                            {fail,Why} -> {fail,Why};
                            _ -> removed
                        end;
                    _ -> missing
                end;
            inspect_row(query) ->
                case ?MODULE:fetch(running) of
                    P when is_pid(P) ->
                        case ?MODULE:forward(reply,x,query) of
                            {fail,_} -> missing;
                            X -> X
                        end;
                    _ -> missing
                end.

            flip_row(on) ->
                _ = case lists:member(named,keys()) of
                        false ->
                            case ?MODULE:fetch(shape) of
                                {ok,#{kind:=file,config:=#{mode:=read}}} -> ?MODULE:remember(edge,hit);
                                _ -> ?MODULE:remember(edge,#{callbacks=>[{reverse,fun lists:reverse/1}]})
                            end;
                        true -> idle
                    end,
                done;
            flip_row(off) ->
                _ = ?MODULE:remember(edge,idle),
                _ = case ?MODULE:fetch(shape) of
                        {ok,#{kind:=file,config:=#{mode:=read}}} ->
                            ?MODULE:remember(edge,{fun(_,_) -> skip end,on});
                        _ -> idle
                    end,
                done.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "probe_rows.erl"));
        if (Body("drop_row").Any(op => Opcode(op) == Allocate)
            || !Body("drop_raw").Any(op => Opcode(op) == Allocate)
            || !Body("inspect_row").Any(op => Opcode(op) == SelectValue)
            || !Body("flip_row").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCheckedMapCallbacks);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSendOperands = "Build send operands together and preserve cycles in receiver and payload moves.";

    private static void VerifySendOperands()
    {
        const string source = """
            -module(message_intervals).
            -export([named/0, nested/2, echo/2, reverse/2, retained/2, swap/2, const/1]).
            named() -> interval_receiver ! {self(),read}, result().
            nested(K,V) -> interval_receiver ! {self(),store,{K,V}}, result().
            echo(P,V) -> P ! {self(),V}.
            reverse(V,P) -> P ! {value,V}, ok.
            retained(P,V) -> P ! {value,V}, after_send(V).
            swap(P,V) -> P ! {P,V}, result().
            const(P) -> P ! {self(),{command,[3]}}.
            result() -> done.
            after_send(V) -> {after_send,V}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "message_intervals.erl"));
        if (!Body("reverse").Any(op => Opcode(op) == Swap)
            || !Body("nested").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 0))
        {
            throw new InvalidOperationException(WrongSendOperands);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedReplies = "Project reply fields before calls and protect the live input across nested dispatch.";

    private static void VerifyProjectedReplies()
    {
        const string source = """
            -module(relay_columns).
            -export([run/2, inspect/1, accept/2, choose/1, decorate/3]).
            run(Msg,Meta) -> relay(incoming,Msg,Meta).
            relay(L,{event,V},#{data:=#{kind:=K,mode:=T}}=M) ->
                P = case V of #{id:=_,payload:=R} -> R; _ -> V end,
                push(L,K,T,P,M);
            relay(L,{event,V},#{data:=#{kind:=K}}=M) ->
                {A,B} = case V of
                    #{id:=_,left:=X,right:=Y} -> {X,Y};
                    _ ->
                        case select(M) of
                            F when is_function(F,1) ->
                                try F(V) of
                                    {X,Y} when is_list(X), is_list(Y) -> {X,Y};
                                    Other -> {invalid,[V,Other]}
                                catch C:R:S -> {raised,[V,{C,R,S}]} end;
                            F when is_function(F,2) ->
                                try F(V,#{size=>size_limit(),flag=>on}) of
                                    Text when is_list(Text) orelse is_binary(Text) -> {text,[Text]};
                                    Other -> {invalid,[V,Other]}
                                catch C:R -> {failed,[V,{C,R}]} end
                        end
                end,
                push(L,K,A,B,M);
            relay(L,{A,B},#{data:=#{kind:=K}}=M) when is_list(A), is_list(B) ->
                push(L,K,A,B,M);
            relay(_,_,_) -> skipped.

            select(#{data:=#{handler:=F}}) -> F;
            select(#{handler:=F}) -> F;
            select(_) -> fun erlang:hd/1.

            size_limit() -> get(test_limit).
            inspect(V) -> push(test,tag,mode,item,#{owner=>p,group=>g,data=>V}).
            push(L,K,T,P,#{owner:=From,group:=Group,data:=Params}) ->
                {A,B} = split(L,K,T),
                Origin = case maps:get(active,Params,false) of true -> enabled; _ -> From end,
                ?MODULE:accept(message,{A,Group,{Origin,B,P}}).
            split(error,K,T) -> {{error,K},T};
            split(_,K,T) -> {K,T}.
            accept(Tag,Value) -> {Tag,Value}.

            choose(#{header:={note,_},info:=R}) when is_map(R) -> {map,[R]};
            choose(#{header:={note,_},left:=X,right:=Y}) ->
                try verify(X,Y) of _ -> {X,Y}
                catch _:_ -> {failed,[X,Y]} end;
            choose(V) -> other(V).
            verify(throw,_) -> throw(denied);
            verify(_,_) -> ok.
            other(V) -> {unknown,V}.

            decorate(red,T,M) -> mark(red,T,M#{color=>red});
            decorate(blue,T,M) -> mark(blue,T,M#{color=>blue}).
            mark(red,warm,M) -> M;
            mark(blue,cold,M) -> M;
            mark(_,T,M) -> M#{extra=>[T]}.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "relay_columns.erl"));
        if (!Body("push").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("choose").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("relay").Count(op => Opcode(op) == Swap) != 3
            || Body("mark").Any(op => Opcode(op) is Allocate or AllocateHeap))
        {
            throw new InvalidOperationException(WrongProjectedReplies);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMailboxStateUpdates = "Retain the binary unit after a caught conversion and consume only the selected message.";

    private static void VerifyMailboxStateUpdates()
    {
        const string source = """
            -module(state_inbox).
            -export([run/1]).
            -record(st,{key,value,attribute,choices=[]}).
            run(Sender) -> handle(Sender,#st{key=tag}).
            handle(Owner,#st{key=K}=S) ->
                _=touch(S),
                receive
                    {Client,write,Raw} ->
                        Opt=identity(),
                        case catch convert(Raw,Opt,Opt) of
                            V when is_binary(V), byte_size(V) < 6 ->
                                _=store(K,V), _=finish(K), Client ! written,
                                handle(Owner,S#st{value=V});
                            _ ->
                                Client ! {invalid,{value,Raw}},
                                handle(Owner,S)
                        end;
                    {Client,choose,Pair} ->
                        case Pair of
                            {A,B} when is_atom(A),is_atom(B) ->
                                Client ! chosen, handle(Owner,S#st{attribute=Pair});
                            _ ->
                                Client ! {invalid,{pair,Pair}}, handle(Owner,S)
                        end;
                    {Client,names,Values} ->
                        case collect(Values) of
                            List when is_list(List) -> Client ! accepted, handle(Owner,S#st{choices=List});
                            _ -> Client ! {invalid,Values}, handle(Owner,S)
                        end;
                    {Client,read} -> Client ! {value,load(K)}, handle(Owner,S);
                    {Client,query} ->
                        R=case S#st.attribute of undefined -> empty; X -> {pair,X} end,
                        Client ! {current,R},handle(Owner,S);
                    {Client,discard} ->
                        Client ! discarded,handle(Owner,S#st{attribute=undefined});
                    {Client,stop} -> complete(Client,Owner,S);
                    _ -> handle(Owner,S)
                after 100 -> handle(Owner,S)
                end.
            touch(V) -> put(latest,V).
            store(K,V) -> put(K,V).
            finish(K) -> put(finished,K).
            load(K) -> get(K).
            collect(bad) -> no;
            collect(V) -> V.
            identity() -> get(name).
            convert(broken,_,_) -> error(invalid);
            convert(Value,_,_) -> Value.
            complete(Client,Owner,S) -> Client ! {done,Owner,S}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "state_inbox.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var entries = Items(table, "Entries").ToArray();
        var binary = entries.FirstOrDefault(entry => (byte)Property(entry, "SizeUnit") == BitSyntaxDefaults.BinaryUnit);
        if (binary is null
            || entries.Count(entry => (int)Property(entry, "TypeUnion") == (int)Property(binary, "TypeUnion")) != 1
            || !Body("handle").Any(op => Opcode(op) == SelectTupleArity)
            || Body("handle").Count(op => Opcode(op) == SelectValue) != 2
            || !Body("handle").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongMailboxStateUpdates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedMailboxEffects = "Keep message identity through dispatch, timeout and record replacement.";

    private static void VerifyProjectedMailboxEffects()
    {
        const string source = """
            -module(mailbox_events).
            -export([ticket/1, wait_ticket/1, run/1, change/2, noop/0]).
            -record(slot,{handle,cmd = [],flags = [],hook}).
            noop() -> ok.
            ticket(Tag) ->
                P = spawn(?MODULE,noop,[]),
                self() ! {Tag,P},
                reply_ticket(P).
            reply_ticket(Peer) ->
                receive
                    {yes,Peer}=Whole -> Whole;
                    {none,Peer} -> missing;
                    {Why,Peer} -> {unknown,Why}
                end.
            wait_ticket(Key) ->
                receive
                    {Key,{ack,[8]}} -> ready;
                    {done,Key,again} -> wait_ticket(Key);
                    {done,Key,Reason} -> {failed,Reason}
                end.
            setup() -> put(log,[]).
            acquire() -> get(choice).
            finish(Parent,S) -> {Parent,S}.
            run(Caller) -> begin_slot(Caller,ctx).
            begin_slot(To,Parent) ->
                setup(),
                case catch acquire() of
                    {found,Ref} ->
                        To ! {created,self()},
                        finish(Parent,#slot{handle=Ref});
                    absent -> To ! {absent,self()};
                    denied -> To ! {denied,self()}
                end.
            change(To,Handle) -> replace(To,ctx,#slot{handle=Handle,cmd=sync}).
            retire(K) -> put(log,[K]).
            send_step(K,Command) -> put(log,[{K,Command}|get(log)]).
            replace(To,Parent,#slot{handle=Old}=S) ->
                setup(),
                case catch acquire() of
                    {found,New} ->
                        _ = retire(Old),
                        receive
                            {ready,Old,_Info} ->
                                _ = send_step(New,S#slot.cmd),
                                To ! {swapped,ok},
                                finish(Parent,S#slot{handle=New})
                        after 2 ->
                            _ = send_step(New,S#slot.cmd),
                            To ! {swapped,late},
                            finish(Parent,S#slot{handle=New})
                        end;
                    absent -> To ! {swapped,absent}, finish(Parent,S);
                    denied -> To ! {swapped,denied}, finish(Parent,S)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mailbox_events.erl"));
        if (!Body("reply_ticket").Any(op => Opcode(op) == SelectValue)
            || !Body("begin_slot").Any(op => Opcode(op) == TrimFrame)
            || !Body("replace").Any(op => Opcode(op) == SelectValue)
            || !Body("replace").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongProjectedMailboxEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedSends = "Validate projections before sending and preserve arbitrary list tails.";

    private static void VerifyCheckedSends()
    {
        const string source = """
            -module(mailbox_send).
            -export([relay/1, stop/1, beat/1, route/2, arbitrary/2]).
            -record(flow,{port,value,steps,check}).
            relay(P) ->
                P ! {self(),{query,[1]}},
                receive {P,{reply,[2|Rest]}} -> {value,Rest} end.
            stop(P) ->
                _ = ping(P),
                receive {closed,P,R} when R =/= skip -> exit(done) end.
            ping(P) -> P ! stopping.
            beat(#flow{port=P,steps=Steps,check=X}) ->
                good = visit(Steps),
                good = check(X),
                P ! {self(),{beat,[3]}}.
            visit([]) -> good;
            visit([go|T]) -> put(progress,go), visit(T).
            check(bad) -> wrong;
            check(_) -> good.
            route(P,none) -> encode(P,[]);
            route(P,V) ->
                case V of
                    B when is_binary(B), byte_size(B) < 100 -> encode(P,B);
                    _ -> ignore
                end.
            encode(P,[]) -> P ! {self(),{item,[1]}};
            encode(P,T) -> P ! {self(),{item,[2|T]}}.
            arbitrary(P,[]) -> P ! {self(),{test,[1]}};
            arbitrary(P,T) -> P ! {self(),{test,[2|T]}}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mailbox_send.erl"));
        if (!Body("beat").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("relay").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 1)
            || Body("encode").Count(op => Opcode(op) == AllocateHeap) != 2
            || Body("arbitrary").Count(op => Opcode(op) == AllocateHeap) != 2)
        {
            throw new InvalidOperationException(WrongCheckedSends);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedSetup = "Keep the protected call separate from the success continuation and narrow only proven field reads.";

    private static void VerifyProtectedSetup()
    {
        const string source = """
            -module(handshake_rows).
            -export([fold_options/2, run_fields/2, via_unchecked/1, launched/0, probe_key/1, assemble/3, read_setting/0, handshake/0, staged/2, announce/2, ping/0]).
            -record(sample,{options=[],callback=none}).

            fold_options([],Acc) -> Acc;
            fold_options([ping=O|Os],Acc) -> fold_options(Os,[O|Acc]);
            fold_options(_,_) -> rejected.

            verified(Os) -> fold_options(Os,[]).
            run_fields(Os,Cb) -> update_options(Os,Cb,#sample{}).
            update_options(Os,Cb,S) ->
                case verified(Os) of
                    L when is_list(L) -> update_callback(Cb,S#sample{options=L});
                    _ -> not_options
                end.
            update_callback(Cb,S) ->
                case Cb of
                    {X,Y} when is_atom(X),is_atom(Y) -> fire(S#sample{callback=Cb});
                    none -> fire(S);
                    _ -> not_callback
                end.
            fire(#sample{options=Os,callback=Cb}) -> process_options(Os), invoke(Cb).
            process_options([]) -> done;
            process_options([ping|Rest]) ->
                ok = ?MODULE:ping(),
                process_options(Rest).
            ping() -> put(sample_ping,true), ok.
            invoke(Cb) ->
                case Cb of
                    none -> skipped;
                    {X,Y} -> erlang:apply(X,Y,[])
                end.
            via_unchecked(X) -> fire_unchecked(#sample{callback=X}).
            fire_unchecked(#sample{callback=Cb}) -> invoke_unchecked(Cb).
            invoke_unchecked(Cb) ->
                case Cb of
                    none -> skipped;
                    {X,Y} -> erlang:apply(X,Y,[])
                end.

            launched() ->
                case ?MODULE:probe_key(sample_process) of
                    undefined ->
                        V = ?MODULE:assemble(group,entry,[self(),?MODULE:probe_key(sample_argument)]),
                        finish_launch(V);
                    V -> {existing,V}
                end.
            probe_key(K) -> get(K).
            assemble(G,K,L) -> {G,K,L}.
            finish_launch(V) -> {created,V}.

            record_problem(I) -> put(sample_problem,I).
            read_setting() ->
                case ?MODULE:probe_key(sample_setting) of
                    {present,[[]]} -> empty;
                    absent -> throw(missing);
                    {present,[[X|_]|_]} ->
                        record_problem({{invalid,list_to_atom(X)},{config,entry,[]}}),
                        throw(invalid)
                end.

            init_stage() -> ok.
            segment() -> "a".
            suffix_text() -> "b".
            staged({input,"root:a/b"},[setting]) ->
                case get(sample_mode) of
                    throw_now -> throw(inside);
                    Other -> Other
                end.
            announce(issued,V) -> put(sample_announced,V).
            await_stage(V) ->
                receive
                    {V,go} -> ready;
                    {V,more} -> await_stage(V);
                    {V,stop,R} -> {failed,R}
                end.
            handshake() ->
                init_stage(),
                Input = "root:" ++ segment() ++ "/" ++ suffix_text(),
                try ?MODULE:staged({input,Input},[setting]) of
                    V when is_atom(V) ->
                        case await_stage(V) of
                            ready -> ?MODULE:announce(issued,V), {accepted,V};
                            {failed,R} -> record_problem({{failure,R},context}), rejected
                        end
                catch
                    _:R -> record_problem({{exception,R},context}), recovered
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "handshake_rows.erl"));
        if (!Body("read_setting").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("invoke").Any(op => Opcode(op) == Swap)
            || !Body("launched").Any(op => Opcode(op) == TrimFrame)
            || !Body("handshake").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongProtectedSetup);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetainedSendInputs = "Save the live continuation before sending and keep the selective receive after its leading effects.";

    private static void VerifyRetainedSendInputs()
    {
        const string source = """
            -module(leading_calls).
            -export([post/2, dispatch/2, observe/1]).
            post(P,Item) when is_pid(P) ->
                P ! {posted,self(),Item},
                continue(P,25,idle).
            continue(P,N,State) -> {P,N,State}.
            dispatch(Key,P) ->
                P ! {self(),sent},
                complete(Key).
            complete(Key) -> {done,Key}.
            observe(Source) ->
                open(),
                subscribe(Source,true),
                receive {offline,Source} -> accepted() end.
            open() -> put(active,opening).
            subscribe(Source,Flag) -> put(active,{Source,Flag}).
            accepted() -> erase(active).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "leading_calls.erl"));
        if (!Body("observe").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("dispatch").Any(op => Opcode(op) == Swap)
            || !Body("post").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 1))
        {
            throw new InvalidOperationException(WrongRetainedSendInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedSizeOperands = "Preserve X0 until checked extraction and schedule independent tail arguments by dependency.";

    private static void VerifyCheckedSizeOperands()
    {
        const string source = """
            -module(measured_pairs).
            -export([run/2, relay/3, chain/3, rebound/2, take/3]).
            relay(X,Y,Options) ->
                Meta=proplists:get_value(meta,Options,[]),
                Mod=proplists:get_value(receiver,Meta,?MODULE),
                Mod:take(X,Y,Options).
            chain(X,Y,Options) ->
                Meta=proplists:get_value(meta,Options,[]),
                Info=proplists:get_value(info,Meta,[]),
                Mod=proplists:get_value(receiver,Info,?MODULE),
                Mod:take(Y,X,Options).
            rebound(X,Options) ->
                Meta=proplists:get_value(meta,Options,[]),
                X=proplists:get_value(receiver,Meta,?MODULE),
                X:take(X,X,Options).
            take(X,Y,Z) -> {X,Y,Z}.
            run(Payload,Params) ->
                Place=proplists:get_value(where,Params,default()),
                Limit=proplists:get_value(limit,Params,19),
                Mode=[read,{kind,raw}],
                {ready,Ref}=begin_read({place,Place},zero,Mode,Limit),
                Packet=wrap(recode(Payload)),
                pushed=push(Ref,Packet),
                {size,<<N:16>>}=measure(Ref,2,Limit),
                {row,Result}=collect(Ref,N,Limit),
                closed=finish(Ref),
                unpack(Result).
            default() -> put(step,default), home.
            begin_read({place,P},zero,[read,{kind,raw}],L) -> put(step,{open,P,L}), get(initial).
            wrap(X) -> {packet,X}.
            recode(X) -> {input,X}.
            push(R,P) -> put(sent,{R,P}), get(action).
            measure(_Ref,2,_L) -> get(size).
            collect(R,N,L) -> put(collected,{R,N,L}), get(row).
            finish(Ref) -> put(step,{closed,Ref}), get(last).
            unpack(Row) -> {read,Row}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "measured_pairs.erl"));
        if (!Body("run").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("run").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("run").Any(op => Opcode(op) == BinaryMatch)
            || new[] { "relay", "chain" }.Any(name => !Body(name).Where(op => Opcode(op) == Move)
                .TakeLast(5).Select(op => (int)Value(Items(op, "Operands").Last())).SequenceEqual(new[] { 2, 3, 1, 4, 0 })))
        {
            throw new InvalidOperationException(WrongCheckedSizeOperands);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrderedRequestFields = "Preserve the original tuple on projection failure and keep closure captures alive.";

    private static void VerifyOrderedRequestFields()
    {
        const string source = """
            -module(request_fields).
            -export([lookup_item/2, read_part/3, checked_part/3, project_send/2]).
            -record(request_row,{key,value,flags}).
            -record(list_request,{}).
            -record(item,{id,label}).

            read_part(Key,Value,Options) ->
                Context = proplists:get_value(context,Options,[]),
                Flags = 1 bor 8,
                Request = #request_row{key=Key,value=Value,flags=Flags},
                Response = ?MODULE:project_send(Request,Context),
                {reply,{part,_,Data}} = Response,
                Data.

            checked_part(Key,Value,Options) ->
                Context = proplists:get_value(context,Options,[]),
                Flags = 1 bor 8,
                Request = #request_row{key=Key,value=Value,flags=Flags},
                Response = ?MODULE:project_send(Request,Context),
                {reply,{part,_,Key}} = Response,
                Key.

            project_send(Request,Context) ->
                put(request_trace,{Request,Context}),
                get(project_reply).

            matches_item(#item{label=Label},Name) -> Label =:= Name.

            lookup_item(Kind,Options) ->
                Context = proplists:get_value(context,Options,[]),
                Request = #list_request{},
                Response = ?MODULE:project_send(Request,Context),
                {entries,Rows} = Response,
                Name = atom_to_list(Kind),
                Hits = lists:filter(fun(Row) -> matches_item(Row,Name) end,Rows),
                case Hits of
                    [#item{id=Id}|_Other] -> {found,{id,Id}};
                    _ -> {missing,entry}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "request_fields.erl"));
        if (!Body("read_part").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("lookup_item").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("read_part").Any(op => Opcode(op) == TrimFrame)
            || !Body("lookup_item").Any(op => Opcode(op) == GetHead))
        {
            throw new InvalidOperationException(WrongOrderedRequestFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMeasuredFieldPairs = "Re-evaluate fallible list conversions and prove all producers return a binary before direct sizing.";

    private static void VerifyMeasuredFieldPairs()
    {
        const string source = """
            -module(field_sizes).
            -export([build_fields/1, wrap_fields/1, wrap_unproved/1, different_fields/1]).
            -define(NORMAL_FIELD(X), (if is_binary(X) -> X; is_list(X) -> list_to_binary(X); X == absent -> <<>> end)).
            -define(LENGTH_FIELD(X), (byte_size(?NORMAL_FIELD(X))):16, (?NORMAL_FIELD(X))/binary).

            wrap_fields(X) -> sized_fields(build_fields(X)).
            sized_fields(B) -> <<(byte_size(B)):16,B/binary>>.
            build_fields({zero}) -> <<7>>;
            build_fields({fields,A,B,T}) ->
                <<9,?LENGTH_FIELD(A),?LENGTH_FIELD(B),T:8>>.

            wrap_unproved(X) -> unproved_size(maybe_fields(X)).
            maybe_fields(raw) -> dirty;
            maybe_fields(X) -> <<X:8>>.
            unproved_size(B) -> <<(byte_size(B)):16,B/binary>>.
            different_fields({fields,A,B,T}) ->
                <<9,(byte_size(?NORMAL_FIELD(A))):16,(?NORMAL_FIELD(B))/binary,T:8>>.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "field_sizes.erl"));
        if (!Body("build_fields").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || Body("sized_fields").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !Body("unproved_size").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !Body("build_fields").Any(op => Opcode(op) == SelectTupleArity))
        {
            throw new InvalidOperationException(WrongMeasuredFieldPairs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongLengthDrivenCursor = "Restore the input on failure and preserve the body suffix for a failed length match.";

    private static void VerifyLengthDrivenCursor()
    {
        const string source = """
            -module(slice_products).
            -export([unpack/1, by_name/2, any_name/2]).
            unpack(<<19>>) -> empty;
            unpack(<<4>>) -> {none};
            unpack(<<23,N:16,B/binary>>) -> {rows, rows(B, [], N)};
            unpack(<<7,N:8,B:N/binary>>) -> {values, split(B)}.

            rows(<<>>, Acc, 0) -> lists:reverse(Acc);
            rows(<<N:8,X:N/binary,M:16,Y:M/binary,Rest/binary>>, Acc, K) ->
                R = {row,Y,X},
                rows(Rest, [R | Acc], K - 1).

            split(<<M:8,A:M/binary,Rest/binary>>) ->
                <<N:16,B:N/binary>> = Rest,
                {value,A,B}.

            by_name(Name, Entries) ->
                Str = atom_to_list(Name),
                lists:filter(fun(X) -> named(X,Str) end, Entries).
            named({item,_,Bin}, Target) ->
                <<N:8,Key:N/binary,_/binary>> = Bin,
                binary_to_list(Key) == Target.
            any_name({item,_,Bin}, Target) ->
                <<N:8,Key:N/binary,_/binary>> = Bin,
                binary_to_list(Key) == Target.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "slice_products.erl"));
        if (!Body("named").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("unpack").Any(op => Opcode(op) == SelectValue)
            || Body("rows").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || Body("split").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !Body("any_name").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongLengthDrivenCursor);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrdinalProductFields = "Reserve identities in tuple order and reuse the captured register only at its final read.";

    private static void VerifyOrdinalProductFields()
    {
        const string source = """
            -module(closure_products).
            -export([run/1, open/1]).
            -record(task,{level,produce,check}).
            run(X) ->
                Rows=[#task{level=1,produce=fun() -> {first,X} end,check=fun(V) -> put(first,V) end},
                      #task{level=2,produce=fun() -> {second,X} end,check=fun(V) -> put(second,V) end}],
                done=fold(Rows),
                ?MODULE:open(end_of_work).
            fold([]) -> done;
            fold([#task{produce=Make,check=Check}|Tail]) ->
                Check(Make()),
                fold(Tail).
            open(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "closure_products.erl"));
        var builds = Body("run").Where(op => Opcode(op) == MakeFun).ToArray();
        if (!Body("run").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 0)
            || !builds.Select(op => (int)Value(Items(op, "Operands").ElementAt(1))).SequenceEqual(new[] { 1, 2, 0, 3 })
            || Body("-run/1-fun-3-").Any(op => Opcode(op) == TailExternalCall)
            || !Body("-run/1-fun-2-").Any(op => Opcode(op) == TailExternalCall))
        {
            throw new InvalidOperationException(WrongOrdinalProductFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClosureArityGroups = "Select callback arms by tuple arity without discarding the original term on failure.";

    private static void VerifyClosureArityGroups()
    {
        const string source = """
            -module(payload_alternatives).
            -export([receiver/0, dispatch_item/0, different_keys/0]).
            receiver() ->
                fun({item,V,_}) -> pass_value(V,[{keep,all}]);
                   ({denied,R}) -> {bad,{reason,R}};
                   (Any) -> {bad,{whole,Any}}
                end.
            pass_value(V,K) -> {V,K}.

            dispatch_item() ->
                fun({item,{data,8,[X]},_}) ->
                        case X of
                            {row,[3,5],_,left} -> {done,lists:flatten(io_lib:format("left",[]))};
                            {row,[3,5],_,right} -> {done,lists:flatten(io_lib:format("right",[]))};
                            _ -> {bad,{part,X}}
                        end;
                   ({denied,R}) -> {bad,{reason,R}};
                   (Any) -> {bad,{whole,Any}}
                end.

            different_keys() ->
                fun({item,{data,8,[X]},_}) ->
                        case X of
                            {row,[3],_,left} -> {done,lists:reverse([x])};
                            {row,[4],_,right} -> {done,lists:reverse([y])};
                            _ -> {bad,{part,X}}
                        end;
                   ({denied,R}) -> {bad,{reason,R}};
                   (Any) -> {bad,{whole,Any}}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "payload_alternatives.erl"));
        if (!Body("-receiver/0-fun-0-").Any(op => Opcode(op) == SelectTupleArity)
            || !Body("-dispatch_item/0-fun-0-").Any(op => Opcode(op) == SelectValue)
            || Body("-dispatch_item/0-fun-0-").Count(op => Opcode(op) == Allocate) != 2)
        {
            throw new InvalidOperationException(WrongClosureArityGroups);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedCallbackRows = "Trim dead inputs after the checked producer and keep distinct action and verification lifetimes.";

    private static void VerifyCheckedCallbackRows()
    {
        const string source = """
            -module(row_callbacks).
            -export([begin_batch/3, prepare/1, observe/2, complete/0, dispatch/2]).
            begin_batch(X,A,B) ->
                Options = [{input,X}],
                {ready,_Unused} = ?MODULE:prepare(Options),
                ?MODULE:observe(A,B),
                revisit(A),
                ?MODULE:complete().
            prepare([{input,V}]) -> put(prepared,V), V.
            observe(K,V) -> put(K,V).
            revisit(K) -> put(seen,get(K)).
            complete() -> get(seen).

            dispatch(A,B) ->
                Jobs = [
                    {task,red,fun() -> throw(A) end,1,fun(X) -> {caught,X} end},
                    {task,blue,fun() -> B end,2,fun(Y) -> Y end}
                ],
                walk_jobs(Jobs).
            walk_jobs([]) -> finished;
            walk_jobs([{task,Kind,Action,Seq,Inspect}|Rest]) ->
                ?MODULE:observe(enter,[Seq,Kind]),
                case Inspect((catch Action())) of
                    {normal,V} -> ?MODULE:observe(result,[V]), ignored;
                    {caught,Why} -> ?MODULE:observe(recovered,[Why])
                end,
                walk_jobs(Rest).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "row_callbacks.erl"));
        if (!Body("begin_batch").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 2)
            || Body("begin_batch").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("walk_jobs").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 3))
        {
            throw new InvalidOperationException(WrongCheckedCallbackRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedSpineInputs = "Require a nonempty head proof before strengthening a list guard and keep checked key equality.";

    private static void VerifyCheckedSpineInputs()
    {
        const string source = """
            -module(spine_inputs).
            -export([group/1, edge_group/1, take_group/2, checked/2, unwrap/2, identify/1]).
            -record(row,{path,kind,value}).

            group(C) -> collect(C,[a,b]).
            collect(C,[H|_]=L) when is_list(H) -> ?MODULE:take_group(C,L);
            collect(C,X) -> collect(C,[X]).
            edge_group(C) -> collect_edge(C,[[]]).
            collect_edge(C,[H|_]=L) when is_list(H) -> ?MODULE:take_group(C,L);
            collect_edge(C,X) -> collect_edge(C,[X]).
            take_group(C,L) -> {C,L}.

            checked({answer,1,Items},C) -> catch use_rows(Items,C,[]);
            checked(Other,_) -> {invalid,{reply,Other}}.
            use_rows(fail,C,_) -> throw({caught,C});
            use_rows(Items,C,Acc) -> {Items,C,Acc}.

            unwrap(#row{path=Path}=R,Table) ->
                case lists:reverse(Path) of
                    [end_tag|Rest] -> resolve(lists:reverse(Rest),R,Table);
                    _ -> resolve(Path,R,Table)
                end.
            resolve(Path,#row{kind=Expected,value=Value}=R,Table) ->
                case ?MODULE:identify(Path) of
                    {yes,Key} ->
                        case lists:keysearch(Key,1,Table) of
                            {value,{Key,Expected}} -> Value;
                            {value,{Key,Actual}} -> reject({wrong,{Actual,R}});
                            false -> reject({missing,{Key,R}})
                        end;
                    {no,Why} -> reject({invalid,{Why,R}})
                end.
            identify([K]) -> {yes,K};
            identify([]) -> {no,empty};
            identify(_) -> malformed.
            reject(V) -> {error,V}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "spine_inputs.erl"));
        if (!Body("resolve").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("checked").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("unwrap").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("collect").Any(op => Opcode(op) == IsNonemptyList)
            || !Body("unwrap").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongCheckedSpineInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedCallInputs = "Read constructor fields before swapping the forwarded parameter and keep self/0 live until the list is built.";

    private static void VerifyGuardedCallInputs()
    {
        const string source = """
            -module(guarded_inputs).
            -export([relay/3, forward/1, split/3, report/3, keep/4]).
            relay(A,B,P) when is_pid(P) ->
                report(P,reply,{A,B}), accepted.
            split(A,B,P) when is_pid(P) ->
                report(P,reply,{A,P}), sent.
            report(P,Tag,Item) -> P ! {Tag,Item}.
            forward(L) when is_list(L) ->
                ?MODULE:keep({selector,x},tag,[self(),L],[]).
            keep(A,B,C,D) -> {A,B,C,D}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_inputs.erl"));
        if (!Body("relay").Any(op => Opcode(op) == Swap)
            || !Body("split").Any(op => Opcode(op) == Swap)
            || Body("forward").Any(op => Opcode(op) is Allocate or AllocateHeap))
        {
            throw new InvalidOperationException(WrongGuardedCallInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackAlternatives = "Keep the fallback when projections differ and prepare tagged fields in call order.";

    private static void VerifyCallbackAlternatives()
    {
        const string source = """
            -module(callback_choices).
            -export([notify/2, inform/2, adjust/3, choose/3, relay/0, varying/1, dispatch/2, cleanup/0, output/2, dynamic_note/2]).
            notify(halt,S) ->
                (catch ?MODULE:cleanup()),
                {done,normal,S};
            notify(M,S) ->
                note("unknown",[M]),
                {again,S}.

            inform({event,X,Y},S) ->
                capture(X,Y),
                {again,S};
            inform(M,S) ->
                note("other",[M]),
                {again,S}.

            cleanup() -> put(saved_event,cleanup),throw(ignored).
            capture(X,Y) -> put(saved_event,{X,Y}).
            note(F,A) -> catch ?MODULE:output("Prefix: " ++ F ++ "!",A).
            output(F,A) -> put(saved_event,{F,A}),throw(caught).
            dynamic_note(F,A) -> catch ?MODULE:output("Prefix: " ++ F ++ "!",A).

            adjust({old,_},S,_) -> {ok,S};
            adjust(_,S,_) -> {ok,S}.
            choose({old,_},S,_) -> {ok,S};
            choose(_,_,Extra) -> {ok,Extra}.

            relay() -> send_one(fixed).
            send_one(Arg) -> ?MODULE:dispatch(single,Arg).
            varying(true) -> send_mixed(left);
            varying(false) -> send_mixed(right).
            send_mixed(Arg) -> ?MODULE:dispatch(mixed,Arg).
            dispatch(K,V) -> {K,V}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_choices.erl"));
        if (!Body("inform").Any(op => Opcode(op) == Swap)
            || Body("adjust").Count(op => Opcode(op) == Return) != 1
            || Body("choose").Count(op => Opcode(op) == Return) != 2)
        {
            throw new InvalidOperationException(WrongCallbackAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGroupedReads = "Release the option input at its last read and the record fields after each checked call.";

    private static void VerifyGroupedReads()
    {
        const string source = """
            -module(manager_groups).
            -export([boot/1, accept/2, identify/0, pipeline/1, query/1, remember/2, audit/3]).
            -record(entry,{owner}).
            remember(K,V) -> put(K,V).
            response({raise,X}) -> throw(X);
            response(X) -> X.
            boot([Who,Arg]) ->
                ?MODULE:remember(phase,starting),
                case (catch response(Arg)) of
                    {ready,R} -> {done,R#entry{owner=Who}};
                    {failed,Reason} -> {retry,Reason};
                    Else -> {miss,Else}
                end.

            audit(A,B,C) -> put(audit,{A,B,C}), get(answer).
            accept(A,B) ->
                case ?MODULE:audit(A,mid,B) of
                    fine -> fine;
                    Other -> reject({denied,Other})
                end.
            identify() ->
                case ?MODULE:audit(a,b,self()) of
                    fine -> fine;
                    Other -> reject({refused,Other})
                end.
            reject(X) -> throw({trace,X}).

            pick(Key,Opts,Default) -> maps:get(Key,Opts,Default).
            fallback() -> get(fallback).
            query(Opts) ->
                X = pick(x,Opts,1),
                Y = pick(y,Opts,2),
                Z = pick(z,Opts,3),
                Parts = [{x,X},{y,Y},{z,Z}],
                A = pick(a,Opts,four),
                B = pick(b,Opts,five),
                {found,C} = fallback(),
                D = pick(d,Opts,C),
                Rest = [{a,A},{b,B},{more,[{one,D},{two,D}]}],
                {D,Parts,Rest}.
            pipeline(Opts) ->
                {K,Parts,Rest} = query(Opts),
                ?MODULE:remember(K,Parts),
                store_rest(Rest),
                finish(),
                {done,#entry{}}.
            store_rest(Rest) -> put(rest,Rest).
            finish() -> put(phase,finished).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "manager_groups.erl"));
        if (!Body("boot").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("query").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("pipeline").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Property(Items(Body("pick").Single(op => Opcode(op) == GetMapElements), "Operands").ElementAt(3), "TypeIndex") is not int
            || !Body("query").Any(op => Opcode(op) == TrimFrame)
            || Body("pipeline").Any(op => Opcode(op) == Swap))
        {
            throw new InvalidOperationException(WrongGroupedReads);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFallbackReplyColumns = "Keep the original term available on tag and arity rejection and share the reply continuation.";

    private static void VerifyFallbackReplyColumns()
    {
        const string source = """
            -module(column_replies).
            -export([deliver/3, action/3, action/1, list_effect/2, record_effect/2]).
            deliver({normal,A,B},_From,S) ->
                R = (catch ?MODULE:action(item,A,B)),
                {accepted,R,S};
            deliver({raised,A,B},_From,S) ->
                R = (catch ?MODULE:action(raise,A,B)),
                {accepted,R,S};
            deliver({single,A},_From,S) ->
                R = (catch ?MODULE:action(A)),
                {accepted,R,S};
            deliver(Q,From,S) ->
                ?MODULE:record_effect(unknown,[Q,From]),
                {accepted,{error,{original,Q}},S}.
            action(raise,A,B) -> throw({thrown,B,A});
            action(Tag,A,B) -> {Tag,A,B}.
            action(A) -> {seen,A}.

            list_effect(simple,{A,B}) ->
                ?MODULE:record_effect(single,[A,B]), sent;
            list_effect(parts,{Id,Data}) ->
                {A,B} = Data,
                ?MODULE:record_effect(split,[Id,B,A]), sent;
            list_effect(group,{Id,Data}) ->
                Z = case Data of
                        {A,B,C} -> ?MODULE:record_effect(long,[B,A,C]);
                        {A,B} -> ?MODULE:record_effect(short,[A,B])
                    end,
                ?MODULE:record_effect(joined,[Id,lists:reverse(Z)]), sent;
            list_effect(Tag,Payload) ->
                ?MODULE:record_effect(other,[Tag,Payload]), skipped.
            record_effect(Tag,L) -> put(effect_row,{Tag,L}), L.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "column_replies.erl"));
        if (Body("deliver").Count(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2) != 3
            || Value(Items(Body("list_effect").Where(op => Opcode(op) == PutList).ElementAt(3), "Operands").ElementAt(2)) != 0
            || !Body("list_effect").Any(op => Opcode(op) == SelectValue)
            || !Body("list_effect").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongFallbackReplyColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongAcquisitionLifetimes = "Keep the cleanup value and exception separate and reserve a resource slot only for a dynamic result.";

    private static void VerifyAcquisitionLifetimes()
    {
        const string source = """
            -module(cleanup_fold).
            -export([run/1, checked/1, retained/1, dynamic/1]).
            mark(S) ->
                put(events,[S|get(events)]),
                case get(S) of
                    stop -> exit(stopped);
                    toss -> throw(thrown);
                    fail -> error(failed);
                    _ -> ok
                end.
            acquire() -> mark(acquire), handle.
            setup(handle,mode,3,-2,flag,mode) -> mark(setup).
            setup(handle) -> mark(setup).
            step(handle,X,done) -> mark(step), [X].
            step(handle,X) -> mark(step), [X].
            post(handle) -> mark(post).
            post(handle,X) -> put(retained,X), mark(post).
            release(handle) -> mark(release).

            run(X) ->
                H = acquire(),
                Out = try
                    setup(H,mode,1+2,-2,flag,mode),
                    R = step(H,X,done),
                    post(H),
                    R
                after
                    release(H)
                end,
                iolist_to_binary(Out).

            checked(X) ->
                try iolist_size(X) of
                    N ->
                        if
                            N >= 2 ->
                                H = acquire(),
                                Out = try
                                    setup(H),
                                    R = step(H,X),
                                    post(H),
                                    R
                                after
                                    release(H)
                                end,
                                iolist_to_binary(Out);
                            true -> erlang:error(short)
                        end
                catch
                    _:_ -> erlang:error(invalid)
                end.

            retained(X) ->
                H = acquire(),
                Out = try
                    setup(H),
                    R = step(H,X),
                    post(H,X),
                    R
                after
                    release(H)
                end,
                iolist_to_binary(Out).

            select_handle() -> get(handle_key).
            dynamic(X) ->
                H = select_handle(),
                Out = try
                    setup(H),
                    R = step(H,X),
                    post(H),
                    R
                after
                    release(H)
                end,
                iolist_to_binary(Out).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cleanup_fold.erl"));
        if (!Body("run").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("checked").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("dynamic").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("dynamic").Count(op => Opcode(op) == TrimFrame) != 2
            || Body("checked").Count(op => Opcode(op) == TryCase) != 2)
        {
            throw new InvalidOperationException(WrongAcquisitionLifetimes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDisjointGuardRanges = "Preserve integer range failures and use a tagged tuple only for the invariant lookup key.";

    private static void VerifyDisjointGuardRanges()
    {
        const string source = """
            -module(range_pairs).
            -export([splice/2, range/1, overlap/1, opts/0, guarded_opts/0, fixed/2, alternating/2, restore/1, resume/1]).
            -record(params,{method,chunk,mode}).

            splice([],R) when is_list(R) -> R;
            splice([],R) -> [R];
            splice(L,[]) -> L;
            splice(L,[R]) -> [L,R];
            splice(L,R) -> [L,R].

            range(N) when is_integer(N) andalso
                          ((17 =< N andalso N < 24) orelse (-6 =< N andalso N =< -2)) -> N;
            range(_) -> erlang:error(bad_interval).
            overlap(N) when is_integer(N) andalso
                            ((0 =< N andalso N < 4) orelse (1 =< N andalso N =< 7)) -> N;
            overlap(_) -> erlang:error(overlap_rejected).

            opts() -> #params{method=fun twice/1,chunk=3 bsl 3,mode=level(cold)}.
            guarded_opts() -> #params{method=fun twice/1,chunk=3 bsl 3,mode=level(warm)}.
            twice(N) -> N*2.
            level(cold) -> 7;
            level(warm) -> put(observed_field,seen), 13;
            level(_) -> erlang:error(invalid_level).

            fixed(Rows,Default) -> scan(Rows,watched,Default).
            scan([],_,Default) -> Default;
            scan([{K,V}|_],K,_) -> V;
            scan([_|Tail],K,Default) -> scan(Tail,K,Default).
            alternating(Rows,true) -> choose(Rows,first,none);
            alternating(Rows,false) -> choose(Rows,second,none).
            choose([],_,Default) -> Default;
            choose([{K,V}|_],K,_) -> V;
            choose([_|Tail],K,Default) -> choose(Tail,K,Default).

            restore(C) -> take(C,stored).
            resume(C) -> take(C,pending).
            take(C,K) ->
                case fetch(C) of
                    {found,{K,V}} -> cleared=drop_entry(C), V;
                    missing -> []
                end.
            fetch(C) -> get(C).
            drop_entry(C) -> erase(C), get(check_ack).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "range_pairs.erl"));
        if (!Body("take").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("range").Count(op => Opcode(op) == IsGreaterOrEqual) != 4
            || !Body("scan").Any(op => Opcode(op) == IsTaggedTuple)
            || Body("choose").Any(op => Opcode(op) == IsTaggedTuple)
            || !Body("take").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongDisjointGuardRanges);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongValidatedCallSeries = "Keep the validation order and use checked callback field proofs only for closed producers.";

    private static void VerifyValidatedCallSeries()
    {
        const string source = """
            -module(series_steps).
            -export([validated/5, change/3, run/1, probe/1, unchecked/2, consume/2]).
            -record(config,{op,n,m}).

            validated(S,A,B,C,D) -> combine(S,check(A),fixed(B),check(C),check(D)).
            check(X) -> put(trail,[X|get(trail)]), X.
            fixed(tag) -> 7;
            fixed(_) -> erlang:error(wrong).
            combine(S,A,B,C,D) -> {S,A,B,C,D}.

            change(S,A,B) ->
                X = check(A),
                Y = check(B),
                Prior = snapshot(S,<<>>,start),
                case replace(S,X,Y) of
                    done -> commit(S,old,Prior), done;
                    Else -> Else
                end.
            snapshot(S,_,_) -> get(S).
            replace(S,X,Y) -> put(S,{X,Y}), get(mode).
            commit(S,K,V) -> done = store(S,K,V).
            store(S,K,V) -> put({S,K},V), get(ack).

            run(S) -> loop(S,config(),[]).
            probe(S) -> invoke(S,second()).
            config() -> #config{op=fun first/3,n=3 bsl 1,m=2}.
            second() -> #config{op=fun last/3,n=6,m=4}.
            first(S,N,K) -> [V|T] = get(S), put(S,T), put(limits,{N,K}), V.
            last(S,N,K) -> {S,N,K}.
            loop(S,C,Acc) ->
                case invoke(S,C) of
                    {wait,_,_}=Info -> Info;
                    {more,V} -> loop(S,C,pair(Acc,V));
                    {done,V} -> pair(Acc,V)
                end.
            pair(A,B) -> {A,B}.
            invoke(S,C) ->
                F = C#config.op,
                N = C#config.n,
                M = C#config.m,
                F(S,N,M).
            unchecked(S,C) ->
                F = C#config.op,
                N = C#config.n,
                M = C#config.m,
                F(S,N,M).

            consume(S,{blocked,Why,Data}) ->
                Old = previous(S,part),
                store(S,part,pair(Old,Data)),
                erlang:error({blocked,Why});
            consume(S,Data) when is_list(Data); is_binary(Data) ->
                Old = previous(S,part),
                pair(Old,Data).
            previous(S,K) -> get({S,K}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "series_steps.erl"));
        if (!Body("validated").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("change").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("invoke").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("consume").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("validated").Count(op => Opcode(op) == Swap) != 1
            || Body("consume").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("unchecked").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongValidatedCallSeries);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrderedBranchInputs = "Evaluate both alternatives in order and free the shared source before applying the selected module.";

    private static void VerifyOrderedBranchInputs()
    {
        const string source = """
            -module(selected_inputs).
            -export([run/0,seed/0,project/1,join/1,target/0,decide/1,accept/1,finish/0]).
            seed() -> put(events,[]), get(seed).
            project(X) -> put(events,[project|get(events)]), X.
            join(L) -> put(events,[join|get(events)]), L.
            target() -> put(events,[target|get(events)]), get(target).
            decide(L) -> put(events,[{test,L}|get(events)]), get(decision).
            accept(Value) -> put(selected,Value), get(answer).
            finish() -> put(done,true), abcd.
            run() ->
                V = ?MODULE:seed(),
                First = ?MODULE:join([?MODULE:project(V),a]),
                Second = ?MODULE:join([?MODULE:project(V),b,c]),
                Target = ?MODULE:target(),
                Value = case ?MODULE:decide(First) of
                    true -> First;
                    false -> Second
                end,
                case ?MODULE:accept(Value) of
                    pass ->
                        apply(Target, finish, []),
                        sent;
                    _ -> {reject,input}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "selected_inputs.erl"));
        if (!Body("run").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("run").Any(op => Opcode(op) == Swap)
            || !Body("run").Any(op => Opcode(op) == DynamicApply)
            || !Body("run").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongOrderedBranchInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedHandlerCleanup = "Preserve all three exception classes and run cleanup on either exit.";

    private static void VerifyCheckedHandlerCleanup()
    {
        const string source = """
            -module(protected_batch).
            -export([run/1, walk/3, recover/1, touch/1]).
            touch(K) ->
                put(events,[K|get(events)]),
                case get(K) of fail -> error(cleanup); Result -> Result end.
            run(F) ->
                ready = ?MODULE:touch(enter),
                try F()
                catch
                    error:R:T -> exit({R,T});
                    throw:R -> throw(R);
                    exit:R -> exit(R)
                after
                    closed = ?MODULE:touch(leave)
                end.
            walk(Items,F,Acc) ->
                ready = ?MODULE:touch(enter),
                try lists:foldl(F,Acc,Items)
                catch
                    exit:E -> exit(E);
                    throw:E -> throw(E);
                    error:E:S -> exit({E,S})
                after
                    closed = ?MODULE:touch(leave)
                end.
            recover(F) ->
                ready = ?MODULE:touch(enter),
                try F()
                catch
                    error:R:T -> exit({R,T});
                    throw:R -> R;
                    exit:R -> exit(R)
                after
                    closed = ?MODULE:touch(leave)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_batch.erl"));
        if (!Body("run").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("walk").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || Body("run").Count(op => Opcode(op) == TryCase) != 2
            || !Body("walk").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCheckedHandlerCleanup);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedOptionEffects = "Test the input before proplist access and order threshold changes before notification.";

    private static void VerifyGuardedOptionEffects()
    {
        const string source = """
            -module(threshold_options).
            -export([open_mode/1, lookup_slot/0, change_mode/1, mode/1]).
            -record(slot,{peer,code}).

            mode(quiet) -> 0;
            mode(small) -> 0;
            mode(wide) -> 12;
            mode([]) -> 0;
            mode(L) when is_list(L) ->
                case lists:member(wide,L) of
                    true -> 12;
                    false -> 0
                end;
            mode(I) when is_integer(I) -> I.

            lookup_slot() ->
                case get(slot_key) of
                    undefined -> erlang:error({missing,slot});
                    S = #slot{} -> S
                end.

            change_mode(M) ->
                Value = mode(M),
                apply_mode(Value).

            apply_mode(V) when is_integer(V) ->
                case lookup_slot() of
                    #slot{code=Prev} when Prev =:= V -> steady;
                    Origin = #slot{peer=P,code=Prev} ->
                        if
                            Prev >= 12, V >= 12 -> ok;
                            Prev < 12, V < 12 -> ok;
                            true -> edge(V bsr 2)
                        end,
                        put(slot_key,Origin#slot{code=V}),
                        notify(P,V),
                        changed
                end.
            edge(N) -> put(crossed,N).
            notify(P,V) -> put(notified,{P,V,get(slot_key)}).

            open_mode(Opts) when is_list(Opts) ->
                M = proplists:get_value(mode,Opts,0),
                Flag = proplists:get_value(enabled,Opts,false),
                V = mode(M),
                #slot{} = prepare(Flag andalso V =:= 0),
                apply_mode(V),
                finish().
            prepare(Condition) ->
                put(prepared,Condition),
                get(preparation).
            finish() -> ready.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "threshold_options.erl"));
        if (!Body("open_mode").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("apply_mode").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("mode").Any(op => Opcode(op) == SelectValue)
            || !Body("open_mode").Any(op => Opcode(op) == IsList)
            || Body("open_mode").Count(op => Opcode(op) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongGuardedOptionEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordProbeFrames = "Place the frame before a dictionary lookup that would expand the live root set.";

    private static void VerifyRecordProbeFrames()
    {
        const string source = """
            -module(binary_rows).
            -export([compare/2, change/2, padded/1, sparse/1, unpack/1, add_ref/1, drop_ref/1]).
            -record(cell,{id,role,notes}).
            -record(packet,{data,length}).

            compare(#cell{id=A},#cell{id=B}) -> A =:= B.
            change(C=#cell{},K) when is_atom(K) -> C#cell{role=K}.

            padded(N) when N > 10 -> #packet{data= <<0:(N*8)>>,length=N};
            padded(N) -> #packet{data= <<0:((10+1)*8)>>,length=N}.
            unpack(#packet{data=B,length=N}) when N > 10 -> B;
            unpack(#packet{data=B,length=N}) ->
                <<Part:N/binary,_/binary>> = B,
                Part.

            add_ref(#packet{}=P) ->
                case get(P) of
                    I when is_integer(I) -> put(P,I+2);
                    undefined -> put(P,2)
                end,
                done;
            add_ref(B) when is_binary(B) ->
                case byte_size(B) > 3 of
                    true -> ok;
                    false -> erlang:error(undersized)
                end,
                add_ref(#packet{data=B,length=byte_size(B)}).

            drop_ref(#packet{}=P) ->
                case erase(P) of
                    undefined -> done;
                    2 -> done;
                    I -> put(P,I-2),done
                end;
            drop_ref(B) when is_binary(B) ->
                drop_ref(#packet{data=B,length=byte_size(B)}).

            sparse(N) when N > 70 -> #packet{data= <<0:(N*8)>>,length=N};
            sparse(N) -> #packet{data= <<0:((70+1)*8)>>,length=N}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "binary_rows.erl"));
        if (!Body("add_ref").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("drop_ref").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Array.FindIndex(Body("add_ref"), op => Opcode(op) == Allocate)
                >= Array.FindIndex(Body("add_ref"), op => Opcode(op) == BifOne)
            || Body("padded").Count(op => Opcode(op) == CreateBinary) != 1
            || Body("sparse").Count(op => Opcode(op) == CreateBinary) != 2
            || Body("padded").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || Body("unpack").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || Body("compare").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongRecordProbeFrames);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackTailRows = "Keep only the output live across non-tail recursion and preserve the input cursor on the skip edge.";

    private static void VerifyCallbackTailRows()
    {
        const string source = """
            -module(cursor_actions).
            -export([run/2, apply_one/3, open_loop/2]).
            run(State,Items) -> repeat(fun apply_one/3,State,Items).
            apply_one(S,H,Flag) -> put(history,[{S,H,Flag}|get(history)]), H.
            repeat(F,S,[Head|Rest]) ->
                Kind = case Rest of [] -> last; _ -> more end,
                case F(S,Head,Kind) of
                    {next,Remainder,Output} -> [Output|repeat(F,S,[Remainder|Rest])];
                    {next,<<>>} -> repeat(F,S,Rest);
                    {next,Output} -> [Output|repeat(F,S,Rest)];
                    {extra,Output} -> [Output|repeat(F,S,[{stop,no_more}])];
                    {stop,Output} -> [Output]
                end.
            open_loop(F,X) -> F(X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cursor_actions.erl"));
        if (!Body("repeat").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("repeat").Count(op => Opcode(op) == TrimFrame) != 3
            || !Body("repeat").Any(op => Opcode(op) == CallFunTyped)
            || Body("open_loop").Any(op => Opcode(op) == CallFunTyped))
        {
            throw new InvalidOperationException(WrongCallbackTailRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedCursorActions = "Keep a protected conversion distinct from the callback cases and retain their original failure values.";

    private static void VerifyProtectedCursorActions()
    {
        const string source = """
            -module(stream_rows).
            -export([step/2, finish_rows/2, drain/1, vector/1]).
            vector([raise]) -> error(short);
            vector([odd]) -> wrong;
            vector(X) -> X.

            step(C,D) when is_list(D) ->
                try ?MODULE:vector(D) of
                    [] -> step(C,<<>>);
                    [H] -> step(C,H);
                    [H|T] ->
                        case step(C,H) of
                            {go,R,V} -> {go,[R|T],V};
                            {go,V} -> {go,T,V}
                        end
                catch _:_ -> error(badarg) end;
            step({alpha,R},D) -> left_edge(R,D,read);
            step({beta,R},D) -> right_edge(R,D,read).

            left_edge(_,split,read) -> {go,<<"c">>,<<"a">>};
            left_edge(_,invalid,read) -> bad;
            left_edge(_,D,read) -> {go,D};
            left_edge(_,_,pull) ->
                [H|T] = get(events),
                put(events,T), H;
            left_edge(_,<<"a">>,last) -> {go,<<"b">>,1};
            left_edge(_,<<"b">>,last) -> {again,2};
            left_edge(_,<<>>,last) -> {end_row,3};
            left_edge(_,<<"!">>,last) -> {other,4};
            left_edge(_,D,last) -> {end_row,D}.
            right_edge(R,D,Op) -> left_edge(R,D,Op).
            reset_row(C) -> put(reset,C).

            drain({alpha,R}=C) ->
                case left_edge(R,<<>>,pull) of
                    {go,_}=Y -> Y;
                    {end_row,D} -> {go,D};
                    {again,H} ->
                        {go,T} = drain(C),
                        {go,iolist_to_binary([H,T])}
                end;
            drain(C={beta,_}) -> error({reject,{context,C}}).

            finish_rows({alpha,R},D) when is_binary(D) ->
                walk(fun left_edge/3,R,D);
            finish_rows({beta,R}=C,D) when is_binary(D) ->
                Y = walk(fun right_edge/3,R,D), reset_row(C), Y;
            finish_rows(C,[]) -> finish_rows(C,<<>>);
            finish_rows(C,[H]) when is_binary(H) -> finish_rows(C,H);
            finish_rows(C,D) ->
                case step(C,D) of
                    {go,R,V} ->
                        case finish_rows(C,R) of {closed,T} -> {closed,[V|T]} end;
                    {go,V} ->
                        case finish_rows(C,<<>>) of {closed,T} -> {closed,[V|T]} end
                end.

            walk(F,R,D) when is_binary(D) ->
                case F(R,D,last) of
                    {go,Next,H} ->
                        case walk(F,R,Next) of {closed,T} -> {closed,[H|T]} end;
                    {again,H} ->
                        case walk(F,R,<<>>) of {closed,T} -> {closed,[H|T]} end;
                    {end_row,H} -> {closed,[H]}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "stream_rows.erl"));
        if (!Body("step").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("drain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("finish_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("walk").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("walk").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("finish_rows").Any(op => Opcode(op) == Swap))
        {
            throw new InvalidOperationException(WrongProtectedCursorActions);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedParameterRows = "Preserve the original option on a failed guard and separate missing keys from non-map input.";

    private static void VerifyTaggedParameterRows()
    {
        const string source = """
            -module(tagged_streams).
            -export([read/2, write/3, build/3, protect/1]).
            read({left,A},K) -> left(A,K);
            read({right,A},K) -> right(A,K);
            read(A,_) -> error({bad_key,{source,A}}).

            write({left,A},item,{ref,B}) when is_reference(B) -> left(A,B);
            write({left,A},item,B) -> right(A,B);
            write({left,A},other,B) -> pair(A,B);
            write({right,A},item,{token,B}) when is_integer(B) -> right(A,B);
            write({right,A},item,B) -> left(A,B);
            write({left,A},K,V) -> triple(A,K,V);
            write({right,A},K,V) -> reverse_triple(A,K,V);
            write(A,_,_) -> error({bad_key,{source,A}}).

            left(A,B) -> {left,A,B}.
            right(A,B) -> {right,A,B}.
            pair(A,B) -> {A,B}.
            triple(A,B,C) -> {A,B,C}.
            reverse_triple(A,B,C) -> {C,B,A}.

            build(red,D,#{tone := T}) -> {ok,{red,pair(D,T)}};
            build(red,D,M=#{}) -> build(red,D,M#{tone => 7});
            build(blue,D,#{}) -> {ok,{blue,step(D)}}.

            protect(X) ->
                try step(X)
                catch error:{fault,R} -> {failed,R}
                end.

            step({fail,R}) -> error(R);
            step({toss,R}) -> throw(R);
            step(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_streams.erl"));
        if (!Body("build").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("protect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("read").Any(op => Opcode(op) == SelectValue)
            || Body("write").Count(op => Opcode(op) == SelectValue) < 2
            || !Body("build").Any(op => Opcode(op) == GetMapElements))
        {
            throw new InvalidOperationException(WrongTaggedParameterRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMapCursorCleanup = "Carry the checked map state through the iterator and keep the original exception through cleanup.";

    private static void VerifyMapCursorCleanup()
    {
        const string source = """
            -module(iterator_options).
            -export([make/2, plain/2, measured/2]).
            make(a,Options) ->
                Handle = {a,initialize()},
                [done = update_key(Handle,K,V) || K := V <- Options],
                {ready,Handle};
            make(b,Options) ->
                Handle = {b,initialize()},
                [done = update_key(Handle,K,V) || K := V <- Options],
                {ready,Handle}.
            initialize() -> put(created,yes), handle.
            update_key(H,K,V) -> put(setting,{H,K,V}), V.
            plain(Data,Options) when is_map(Options) ->
                {ready,H} = make(a,Options),
                try plain(Data,H) after release(H) end;
            plain(Data,{a,H}) ->
                dispatch(fun left/3,H,convert(Data)).
            measured(Data,Options) when is_map(Options) ->
                {ready,H} = make(b,Options),
                try measured(Data,H) after release(H) end;
            measured(Data,{b,H}) ->
                Values = case convert(Data) of
                    [] -> [empty];
                    Original -> Original
                end,
                done = accept(H,count_values(Values)),
                dispatch(fun right/3,H,Values).
            release(H) ->
                put(released,H),
                case get(fail_release) of true -> erlang:error(release_failed); _ -> done end.
            convert(invalid) -> erlang:error(input_error);
            convert(V) -> V.
            count_values(V) -> length(V).
            accept(H,N) -> put(size_check,{H,N}), get(answer).
            dispatch(F,H,V) -> F(H,V,done).
            left(H,V,Tag) -> {l,H,V,Tag}.
            right(H,V,Tag) -> {r,H,V,Tag}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "iterator_options.erl"));
        if (Body("make").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("plain").Any(op => Opcode(op) == TryCase)
            || !Body("measured").Any(op => Opcode(op) == TryCase)
            || !Body("-make/2-lc$^0/1-0-").Any(op => Opcode(op) == TestArity)
            || !Body("-make/2-lc$^1/1-1-").Any(op => Opcode(op) == TestArity))
        {
            throw new InvalidOperationException(WrongMapCursorCleanup);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedArgumentRows = "The catch slot can be reused only after leaving catch. Retain the three cleanup inputs.";

    private static void VerifyProtectedArgumentRows()
    {
        const string source = """
            -module(protected_rows).
            -export([route/2, load_rows/1, parse_rows/1, unsafe_input/2]).
            route(L=[H|_],Mode) when is_tuple(H) -> run_rows(L,Mode);
            route(Source,Mode) ->
                try ?MODULE:load_rows(Source) of
                    {loaded,[L]} -> run_rows(L,Mode)
                catch
                    exit:_ -> throw({failed,{source,Source}})
                end.

            load_rows(stop) -> exit(stopped);
            load_rows(bad) -> error(raised);
            load_rows(other) -> throw(outside);
            load_rows(short) -> {loaded,[]};
            load_rows(long) -> {loaded,[a,b]};
            load_rows(L) -> {loaded,[L]}.

            parse_rows(ignored) -> throw(skipped);
            parse_rows(L) -> {parsed,L}.

            run_rows(L,M) ->
                case catch ?MODULE:parse_rows(L) of
                    {parsed,C} ->
                        A = proplists:get_value(first,C,a),
                        B = proplists:get_value(second,C,1),
                        D = proplists:get_value(third,C,d),
                        case select_row(A,B,D,M) of
                            yes ->
                                Y = perform(C,A,B,D),
                                cleanup(A,B,D), Y;
                            R -> R
                        end;
                    R -> R
                end.

            select_row(A,B,D,pass) when is_integer(B) -> accept(A,B,D,pass);
            select_row(A,B,D,deny) when is_integer(B) -> accept(A,B,D,deny).
            accept(A,B,D,M) when is_integer(B) andalso is_atom(M) ->
                Name = identify(A,B,D),
                case whereis(Name) of
                    P when is_pid(P) -> permit(P,M);
                    _ -> missing
                end.
            identify(_,_,_) -> init.
            permit(_,pass) -> yes;
            permit(_,deny) -> no.
            perform(_,fail,_,_) -> error(operation);
            perform(C,A,B,D) -> {C,D,B,A}.
            cleanup(A,B,D) -> put(cleaned,{A,B,D}).

            unsafe_input(A,M) -> check(A,M).
            check(A,M) when is_integer(A) andalso is_atom(M) -> {M,A}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_rows.erl"));
        if (!Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("run_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("run_rows").Any(op => Opcode(op) == Swap)
            || !Body("run_rows").Any(op => Opcode(op) == TrimFrame)
            || !Body("select_row").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongProtectedArgumentRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProperRecursiveInputs = "Retain rejection for an unknown tail and preserve the original pair on a failed literal test.";

    private static void VerifyProperRecursiveInputs()
    {
        const string source = """
            -module(tagged_choices).
            -export([choose/1,project/1,test/1,first/0,public/1]).
            project(X) -> X.
            choose(X) ->
                case ?MODULE:project(X) of
                    {value,V} -> V;
                    {failed,missing} -> error(no_value)
                end.
            test(X) -> put(history,[X|get(history)]), get(X).
            first() ->
                Inputs = [one,two],
                search(Inputs).
            search([H|T]) ->
                case ?MODULE:test(H) of
                    true -> H;
                    false -> search(T)
                end;
            search([]) -> exhausted.
            public([H|T]) ->
                case ?MODULE:test(H) of
                    true -> H;
                    false -> public(T)
                end;
            public([]) -> not_found.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_choices.erl"));
        if (!Body("choose").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("search").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("choose").Any(op => Opcode(op) == SelectValue)
            || Body("search").Any(op => Opcode(op) == IsNil)
            || !Body("public").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongProperRecursiveInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDeferredEffectRows = "Defer pure constructors until the producer returns and preserve the matching message across the last call.";

    private static void VerifyDeferredEffectRows()
    {
        const string source = """
            -module(deferred_map).
            -export([dispatch/1, descriptor/0, adapt/1, same/1]).
            descriptor() ->
                #{rows => [#{id=>base},#{id=>live, field=>{custom,fun prepare/1}}],
                  note => other, apply_to => fun dispatch/1}.
            adapt(Items) ->
                case proplists:get_value(mode,Items) of
                    {old,V} -> lists:keyreplace(mode,1,Items,{mode,{new,V}});
                    _ -> Items
                end.
            same(V) ->
                case get_pair(V) of
                    {old,V} -> store(V,{matched,V});
                    _ -> V
                end.
            get_pair(_) -> get(test_pair).
            store(A,B) -> {A,B}.
            dispatch(#{brief := yes}) ->
                notice(short,[wrap(seed())]),
                finish(short);
            dispatch(#{actor := Actor, level := Level, name := Name}) ->
                Value = decorate(prepare(Name),outer,[]),
                reset_seen(),
                End = case Actor of
                    {_,_} -> [];
                    _ -> [extra]
                end,
                {ready,Token} = launch([{actor,Actor},{item,Value},{level,Level},{current,seed()},last] ++ End),
                [{cost,N}] = inspect(Token,[cost]),
                notice(long,[wrap(Actor),N,Value]),
                receive
                    {From,complete} ->
                        done = stop(Token),
                        From ! acknowledged
                end.
            notice(Kind,Values) -> put(noticed,{Kind,Values}).
            finish(Kind) -> {finished,Kind}.
            seed() -> get(seed).
            wrap(V) -> {wrapped,V}.
            prepare(Name) -> {prepared,Name}.
            decorate(V,Tag,_) -> {Tag,V}.
            reset_seen() -> erase(launched).
            launch(List) -> put(launched,List),get(launch_result).
            inspect(Token,_) -> put(inspected,Token), get(details).
            stop(Token) -> put(stopped,Token),get(stop_result).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "deferred_map.erl"));
        if (!Body("dispatch").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("dispatch").Any(op => Opcode(op) == TrimFrame)
            || !Body("dispatch").Any(op => Opcode(op) == RemoveMessage))
        {
            throw new InvalidOperationException(WrongDeferredEffectRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongInterruptedMonitorCopies = "A monitor creates a new reference. Keep the interrupted copy cycle intact until after swap folding.";

    private static void VerifyInterruptedMonitorCopies()
    {
        const string source = """
            -module(collected_lookups).
            -export([summary/1, query/2, query/3, notify/1]).
            summary(Id) ->
                try [{Label,Key} || {Label,Key,_} <- rows(entries)] of
                    Pairs -> describe(scan(Id,Pairs))
                catch exit:{empty,_} -> {missing,offline}
                end.
            rows(Name) ->
                case get(Name) of
                    {quit,X} -> exit(X);
                    X -> X
                end.
            scan(_,[]) -> none;
            scan(K,[{V,K}|_]) -> V;
            scan(K,[_|T]) -> scan(K,T).
            describe(none) -> {missing,id};
            describe({unit,local,B,C}) ->
                {yes,N} = probe(),
                T = props(local,B,C,[note]),
                {yes,[{a,local},{extra,N},{b,B}|T]};
            describe({unit,A,B,C}) ->
                T = props(A,B,C,[note]),
                case lookup(A) of
                    {yes,{_,N,_}} -> {yes,[{a,A},{extra,N},{b,B}|T]};
                    _ -> {yes,[{a,A},{b,B}|T]}
                end.
            probe() -> rows(probe_result).
            lookup(A) -> rows(A).
            props(_,_,C,_) -> [{c,C}].

            query(K,L) when is_pid(K) andalso is_list(L) ->
                {yes,S} = summary(K),
                A = proplists:get_value(a,S),
                B = proplists:get_value(b,S),
                C = proplists:get_value(c,S,unset),
                case L of
                    [] -> query(A,B,C);
                    _ -> answer(A,B,C,L)
                end;
            query(A,B) when is_integer(B) -> query(A,B,unset).
            query(A,B,C) when is_integer(B), is_atom(C) -> answer(A,B,C);
            query(A,B,L) when is_integer(B) andalso is_list(L) -> answer(A,B,unset,L).
            answer(A,B,C) -> {A,B,C}.
            answer(A,B,C,L) -> {A,B,C,L}.

            notify({A,B}) -> notify({A,B,added});
            notify({A,B,C}) ->
                Key = build([key],A,B,C),
                Target = resolve(Key),
                Ref = erlang:monitor(process,Target),
                Answer = answer(A,B,C),
                receive {'DOWN',Ref,_,_,_} -> Answer end;
            notify(K) when is_pid(K) ->
                case summary(K) of
                    {yes,S} ->
                        A = proplists:get_value(a,S),
                        B = proplists:get_value(b,S),
                        C = proplists:get_value(c,S,unset),
                        notify({A,B,C});
                    Other -> Other
                end.
            build(_,A,_,_) -> A.
            resolve(A) -> A.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "collected_lookups.erl"));
        if (!Body("summary").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("notify").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("describe").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("notify").Any(op => Opcode(op) == Swap)
            || !Body("notify").Any(op => Opcode(op) == ReceiveMarkerUse)
            || Body("describe").Count(op => Opcode(op) == Swap) != 2)
        {
            throw new InvalidOperationException(WrongInterruptedMonitorCopies);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMixedTagGuards = "Separate scalar keys from tuple tags before opening a catch or allocating a call frame.";

    private static void VerifyMixedTagGuards()
    {
        const string source = """
            -module(column_orders).
            -export([fallback/1,fetch/2,lookup/1,read/2,guarded/2,call/1,alias/2,choose/2]).
            fallback(one) -> shared;
            fallback({one,_}) -> shared;
            fallback({two,_}) -> call(two).
            call(X) -> X.
            lookup(X) -> X.
            fetch(one, X) ->
                case ?MODULE:lookup(X) of
                    {yes, V} -> V;
                    {no, _} -> []
                end;
            fetch({one,_}, X) -> fetch(one,X);
            fetch({two,_}, X) -> call(X).
            read(one,V) -> ?MODULE:call(V);
            read({one,[]},V) -> ?MODULE:call(V);
            read({two,_},V) -> ?MODULE:call({extra,V}).
            guarded(one,V) -> ?MODULE:call(V);
            guarded({one,_},V) -> ?MODULE:call(V);
            guarded({two,_},V) -> catch erlang:exit(V).
            alias(one,V) -> V;
            alias({one,V},V) -> equal;
            alias({two,_},V) -> V.
            choose(one,V) -> call(?MODULE:lookup(V));
            choose({one,_},V) -> call(?MODULE:lookup(V));
            choose({two,_},V) -> call(?MODULE:lookup(V)).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "column_orders.erl"));
        if (!Body("guarded").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("choose").Count(op => Opcode(op) == Allocate) != 3
            || Body("fetch").Count(op => Opcode(op) == SelectValue) != 2
            || !Body("guarded").Any(op => Opcode(op) == CatchEnter))
        {
            throw new InvalidOperationException(WrongMixedTagGuards);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedGuardColumns = "Keep the projected field through the tuple guard and separate the branches of a pair-producing case.";

    private static void VerifyProjectedGuardColumns()
    {
        const string source = """
            -module(guarded_pairs).
            -export([shape/1, route/4, repeated/4]).
            shape({data,{Object,Side}}) when tuple_size(Object) =:= 1 ->
                Result = convert(Object), {Side,Result};
            shape({data,{Object,Side}}) when erlang:tuple_size(Object) =:= 3 ->
                Result = convert(Object), {Side,Result};
            shape({absent,_}) -> {-7,"missing"}.
            convert(Object) -> put(converted,Object), {wrapped,Object}.
            route(basic,A,B,C) -> unchanged(A,B,[],unset,C);
            route({basic,Opts},A,B,C) -> unchanged(A,B,Opts,unset,C);
            route({special,Opts},A,B,C) ->
                {Remaining,Extra} = case proplists:get_value(one,Opts,absent) of
                    absent -> {Opts,[]};
                    Item -> {proplists:delete(one,Opts),[{one,Item}]}
                end,
                changed(A,B,unset,Remaining,C,Extra).
            repeated(basic,A,B,C) -> unchanged(A,B,[],unset,C);
            repeated({basic,Opts},A,B,C) -> unchanged(A,B,Opts,unset,C);
            repeated({special,Opts},A,B,C) ->
                {Remaining,Extra} = case proplists:get_value(one,Opts,absent) of
                    absent -> {Opts,[]};
                    Item -> {proplists:delete(one,Opts),[{one,Item}]}
                end,
                changed(A,B,Extra,Remaining,C,Extra).
            unchanged(A,B,L,D,C) -> {A,B,L,D,C}.
            changed(A,B,D,L,C,E) -> {A,B,D,L,C,E}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_pairs.erl"));
        if (!Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || Body("shape").Count(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1) != 2
            || !Body("shape").Any(op => Opcode(op) == TestArity))
        {
            throw new InvalidOperationException(WrongProjectedGuardColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPreparedArgumentPairs = "Elide the pair check only for a proven result. Keep the original append order and the surviving tag.";

    private static void VerifyPreparedArgumentPairs()
    {
        const string source = """
            -module(prepared_pairs).
            -export([decorate/2, varied/2, choose/4, plain/5, chain/6, unsafe_pair/5]).
            decorate(none,T) -> pack(T);
            decorate(special=A,T) -> pack([{kind,A}|T]);
            decorate(A,T) -> pack([{kind,A}|T]).
            pack(T) -> [start|T].

            varied(none,T) -> pack(T);
            varied(special=A,T) -> pack([{override,A}|T]);
            varied(A,T) -> pack([{kind,A}|T]).

            choose(A,B,K,T) ->
                case K of
                    none -> {B,decorate(A,T)};
                    K -> {fixed,pack([{slot,K}|T])}
                end.

            plain(A,B,T,K,H) ->
                D = proplists:get_value(depth,T,6),
                {Id,L} = choose(A,B,K,[{depth,D},{flag,false}|T]),
                R = [H|L],
                finish(Id,R).

            chain(A,B,K,T,H,S) ->
                D = proplists:get_value(depth,T,6),
                {Id,L} = choose(A,B,K,[{depth,D},{flag,false}]),
                L1 = L ++ T,
                R = [H|L1],
                finish(Id,R ++ S).

            unsafe_pair(A,B,T,K,H) ->
                D = proplists:get_value(depth,T,6),
                {Id,L} = partial(A,B,K,[{depth,D},{flag,false}|T]),
                R = [H|L],
                finish(Id,R).
            partial(bad,_,_,_) -> wrong;
            partial(A,B,K,T) -> choose(A,B,K,T).
            finish(K,T) -> {K,T}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "prepared_pairs.erl"));
        if (!Body("choose").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("plain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("chain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 6)
            || !Body("chain").Any(op => Opcode(op) == Swap)
            || !Body("plain").Any(op => Opcode(op) == TrimFrame)
            || Body("plain").Any(op => Opcode(op) == TestArity)
            || !Body("unsafe_pair").Any(op => Opcode(op) == TestArity)
            || Body("decorate").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongPreparedArgumentPairs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedPrefixCalls = "Preserve the failure boundary of the append and the consumer, with the callback constructed before entering try.";

    private static void VerifyProtectedPrefixCalls()
    {
        const string source = """
            -module(protected_prefix).
            -export([batch/0, submit/4, echo/4, step/1]).
            batch() ->
                try lists:foreach(fun(Item) -> ok = ?MODULE:step(Item) end, [one,two])
                catch _:Reason -> {failed,Reason}
                end.

            step(Item) ->
                put(last,Item),
                case get(stop) of Item -> rejected; _ -> ok end.

            submit(base,{K,V},Tail,Op) ->
                L = [mark,{option,2}|Tail],
                try ?MODULE:echo(K,V,L,Op) of
                    {yes,_}=Y -> Y;
                    {no,_}=N -> N
                catch
                    exit:{blocked,_} -> {stop,{pair,L}};
                    exit:blocked -> {stop,{single,L}}
                end;
            submit({extra,End},{K,V},Tail,Op) ->
                L = [mark,{option,2}|Tail] ++ End,
                case catch ?MODULE:echo(K,V,L,Op) of
                    {'EXIT',R} -> {stop,{reason,R}};
                    {yes,_}=Y -> Y;
                    {no,_}=N -> N
                end.

            echo(K,V,L,Op) ->
                put(called,Op),
                case Op of
                    yes -> {yes,{K,V,L}};
                    no -> {no,L};
                    tagged -> exit({blocked,42});
                    plain -> exit(blocked);
                    other -> exit({bad,42});
                    thrown -> throw(blocked);
                    unknown -> unknown
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_prefix.erl"));
        if (!Body("submit").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("submit").Any(op => Opcode(op) == TryCase)
            || !Body("submit").Any(op => Opcode(op) == CatchEnd)
            || !Body("batch").Any(op => Opcode(op) == AllocateHeap)
            || !Body("batch").Any(op => Opcode(op) == TryCase))
        {
            throw new InvalidOperationException(WrongProtectedPrefixCalls);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClosedPredicateReturns = "An exact predicate can replace true and false returns only when both edges are free of effects. Keep the selector call.";

    private static void VerifyClosedPredicateReturns()
    {
        const string source = """
            -module(predicate_columns).
            -export([present/1,known/1,check/2,fetch/1,opposite/1,ordered/1,guarded/1,request/1,mark/1]).
            present(X) ->
                case ?MODULE:fetch(X) of
                    {yes,0} -> true;
                    _ -> false
                end.
            known(X) ->
                case ?MODULE:fetch(X) of
                    "yes" -> true;
                    _ -> false
                end.
            check(X,K) ->
                case ?MODULE:fetch(X) of
                    K -> true;
                    _ -> false
                end.
            fetch(X) -> put(seen,[X|get(seen)]), X.
            opposite(X) ->
                case ?MODULE:fetch(X) of
                    {yes,0} -> false;
                    _ -> true
                end.
            ordered(X) ->
                case ?MODULE:fetch(X) of
                    {yes,0} -> ?MODULE:mark(true);
                    _ -> false
                end.
            guarded(X) ->
                case ?MODULE:fetch(X) of
                    {yes,V} when is_integer(V) -> true;
                    _ -> false
                end.
            request(Key) ->
                case process_info(self(),Key) of
                    {status,running} -> true;
                    _ -> false
                end.
            mark(X) -> put(flag,yes), X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "predicate_columns.erl"));
        if (new[] { "known", "present" }.Any(name =>
                Body(name).Count(op => Opcode(op) == BifTwo) != 1
                || Body(name).Any(op => Opcode(op) == ExactEqualTest)
                || !Body(name).Any(op => Opcode(op) == ExternalCall))
            || !Body("ordered").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("opposite").Any(op => Opcode(op) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongClosedPredicateReturns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPartialCallCopies = "Retain the original X input until its last read, then order literals and return atom predicates directly.";

    private static void VerifyPartialCallCopies()
    {
        const string source = """
            -module(call_placements).
            -export([report/1,run/2,emit/4,single/1,forward/3,wrapped/1,scan/1,mark/1,read/2,unpack/3]).
            report(X) -> ?MODULE:emit(X,job,complete,[]), ok.
            run({cell,one,V},T) when is_list(T) -> ?MODULE:emit(V,T,0,[]).
            single({rec,_,V}) -> ?MODULE:forward(kind,V,default).
            forward(A,B,C) -> {A,B,C}.
            emit(A,B,C,D) -> put(held,{A,B,C,D}).
            wrapped(X) -> case ?MODULE:read(?MODULE:mark(X), "term") of
                               none -> true;
                               _ -> false
                           end.
            mark(X) -> put(seen,X),X.
            read(X,_) -> X.
            scan(L) -> lists:filter(fun(K) ->
                                           case ?MODULE:mark(K) of
                                               keep -> true;
                                               _ -> false
                                           end
                                    end,L).
            unpack(Head,none,Owner) ->
                ?MODULE:emit(Owner,owner,notify,[Head]), Head;
            unpack(_,_,_) -> ignored.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "call_placements.erl"));

        int[] Targets(string name, int count) =>
            Body(name).Where(op => Opcode(op) == Move).Take(count).Select(op => (int)Value(Items(op, "Operands").Last())).ToArray();

        if (!Targets("report", 3).SequenceEqual(new[] { 2, 3, 1 })
            || !Targets("run", 2).SequenceEqual(new[] { 3, 2 })
            || !Targets("single", 2).SequenceEqual(new[] { 2, 0 })
            || !Targets("unpack", 4).Skip(1).SequenceEqual(new[] { 1, 0, 2 })
            || !Body("wrapped").Any(op => Opcode(op) == BifTwo)
            || !Body("-scan/1-fun-0-").Any(op => Opcode(op) == BifTwo))
        {
            throw new InvalidOperationException(WrongPartialCallCopies);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDeferredLookupRoots = "Keep an unprojected carrier across record checks and retain the counter only on the arithmetic edge.";

    private static void VerifyDeferredLookupRoots()
    {
        const string source = """
            -module(lookup_roots).
            -export([lookup/2,recorded/2,discard/2,consume/1,get_row/1,step/2,write/1,project/1,source/2,pair/2,check/1]).
            -record(meta,{number,id}).
            lookup(_,X) -> X.
            recorded(K,X) ->
                case ?MODULE:lookup(K,X) of
                    {found,V} ->
                        Info = check(K),
                        pair(V,Info#meta.number);
                    absent -> absent
                end.
            discard(K,X) ->
                case ?MODULE:lookup(K,X) of
                    {found,V} -> ?MODULE:consume({K,V});
                    absent -> ignored
                end.
            check(bad) -> wrong;
            check(Key) -> #meta{number=Key}.
            consume(X) -> put(result,X),X.
            pair(A,B) -> {A,B}.
            get_row(Key) ->
                case ?MODULE:project({item,Key}) of
                    [{_,_,V}] -> {out,V};
                    _ -> missing
                end.
            project({item,Key}) -> Key.
            step(Key,Value) ->
                case ?MODULE:source({input,Key},Value) of
                    Result when Result < 17 -> small;
                    Result -> ?MODULE:write({output,Key,Result rem 13})
                end.
            source(_,Value) -> Value.
            write(V) -> put(written,V),V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "lookup_roots.erl"));
        if (!Body("recorded").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("discard").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("recorded").Any(op => Opcode(op) == TrimFrame)
            || !Body("step").Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 1)
            || !Body("step").Any(op => Opcode(op) == GcBifTwo)
            || !Body("get_row").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongDeferredLookupRoots);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedEntryUpdates = "Respect the head match after the update and preserve captured values across the callback.";

    private static void VerifyCheckedEntryUpdates()
    {
        const string source = """
            -module(measured_pairs).
            -export([act/4, one/4, many/4]).
            -record(meta,{columns,origin}).
            act(simple,R,C,T) ->
                Info = read(T),
                pack({T,kind},R,C,Info#meta.origin);
            act(fields,R,C,T) ->
                #meta{origin=O,columns=I} = read(T),
                pack({T,kind},R,C,O,I);
            act(direct,R,C,T) -> pack({T,kind},nil,R,C);
            act(attempt,R,C,T) ->
                case run(fun() -> apply_action({T,kind},mark,fun result/2,R,C) end) of
                    {accepted,V} -> V;
                    {failed,Reason} ->
                        notify(problem,[T,R,C,Reason]),
                        {Id,_Val} = hd(C),
                        {failure,Id}
                end;
            act(ignore,_R,_C,_T) -> ignored.
            pack(A,B,C,D) -> {A,B,C,D}.
            pack(A,B,C,D,E) -> {A,B,C,D,E}.
            run(F) -> F().
            apply_action(T,M,F,R,C) -> F(R,{T,M,C}).
            result(ok,X) -> {accepted,X};
            result(fail,_) -> {failed,bad};
            result(_,_) -> unexpected.
            notify(problem,[_,_,_,bad]) -> noted.
            read(T) -> T.
            fetch(_,Row) -> Row.
            record_result(_) -> ok.
            one(T,R,C,V) ->
                #meta{columns=Widths,origin=Origin} = read(T),
                Position = if Origin == 0 -> C + 1; true -> 2 + Origin - length(Widths) + C end,
                case fetch(T,R) of
                    {found,Row} ->
                        New = setelement(Position,Row,V),
                        record_result(New),
                        changed;
                    missing -> ignored
                end.
            many(T,R,C,F) ->
                #meta{columns=Widths,origin=Origin} = read(T),
                Offset = if Origin == 0 -> 1; true -> 2 + Origin - length(Widths) end,
                case fetch(T,R) of
                    {found,Row} ->
                        New = construct(C,Offset,Row),
                        record_result(New),
                        deliver(F,[R,New]);
                    missing ->
                        {Id,_Val} = hd(C),
                        {failure,Id}
                end.
            construct(C,O,Row) -> {C,O,Row}.
            deliver(F,L) -> {F,L}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "measured_pairs.erl"));
        if (!Body("one").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("many").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("many").Any(op => Opcode(op) == TrimFrame)
            || Body("-act/4-fun-0-").Count(op => Opcode(op) == Swap) != 2)
        {
            throw new InvalidOperationException(WrongCheckedEntryUpdates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRelayedIndexProofs = "Use an offset proof from a dominating branch only on closed forwarding edges.";

    private static void VerifyRelayedIndexProofs()
    {
        const string source = """
            -module(tuple_columns).
            -export([read/3, patch/3, assemble/4, unknown/3]).
            -record(meta,{width,seed,flag,hidden,kind,unused,step}).

            read(Row,Skip,Columns) ->
                R = unpack(Row,Skip),
                pick(Columns,R).

            pick([I|Is],R) -> [element(I,R)|pick(Is,R)];
            pick([],_) -> [].

            unpack(R,0) ->
                [_,_|Rest] = tuple_to_list(R),
                list_to_tuple(Rest);
            unpack(R,N) ->
                list_to_tuple(drop(flatten_key(R),N)).

            drop(L,1) -> L;
            drop([_|L],N) -> drop(L,N-1).

            flatten_key(T) when is_tuple(T) -> walk(tuple_size(T),T,[]).
            walk(I,T,A) when I > 2 ->
                walk(I-1,T,[element(I,T)|A]);
            walk(2,T,A) ->
                case element(2,T) of
                    K when is_tuple(K) -> lists:append(tuple_to_list(K),A);
                    K -> [K|A]
                end.

            patch(Pairs,S,R) ->
                if is_number(S) ->
                    Offset = if S == 0 -> 0; true -> S+0 end,
                    relay(Pairs,Offset,R);
                   true -> error(badarith)
                end.

            relay(Pairs,D,R) -> change(Pairs,D,R).

            unknown([{I,V}|T],D,R) -> unknown(T,D,setelement(I+D,R,V));
            unknown([],_,R) -> R.

            change([{I,V}|T],D,R) -> change(T,D,setelement(I+D,R,V));
            change([],_,R) -> R.

            assemble(Name,Input,S,C) ->
                #meta{width=W,seed=D,flag=F,hidden=H,kind=K,step=N}=metadata(Name),
                Keys = parts(K,Input),
                Chosen = choose(N,Keys),
                Start = length(Chosen)+2,
                Cells = expand(Start,W,F,S,C,H),
                L = complete(D,Cells,Start),
                Key = case Keys of [One] -> One; _ -> list_to_tuple(Keys) end,
                list_to_tuple([Name,Key|L]).

            metadata(bad) -> broken;
            metadata(_) -> #meta{width=4,seed=q,flag=f,hidden=h,kind=k,step=n}.
            parts(k,Input) -> Input.
            choose(n,Keys) -> Keys.
            expand(Start,W,F,S,C,H) -> [{Start,W,F,S,C,H}].
            complete(D,Cells,Start) -> [{D,Start}|Cells].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tuple_columns.erl"));

        bool HasOffsetType(string name)
        {
            object add = Body(name).First(op => Opcode(op) == GcBifTwo);
            object register = Items(add, "Operands").ElementAt(4);

            return register.GetType().GetProperty("TypeIndex")!.GetValue(register) is int;
        }

        if (!HasOffsetType("change") || HasOffsetType("unknown")
            || !Body("change").Any(op => Opcode(op) == Swap)
            || Body("flatten_key").Any(op => Opcode(op) == Allocate)
            || !Body("unpack").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongRelayedIndexProofs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConsumedListRoots = "Recompute the remaining frame only after the last constructor read and keep a dynamic element checked.";

    private static void VerifyConsumedListRoots()
    {
        const string source = """
            -module(projected_lists).
            -export([dispatch/6, examine/2, info/1, notify/2]).
            -record(spec,{field,types,start}).
            info(invalid) -> unknown;
            info({F,T,S}) -> #spec{field=F,types=T,start=S}.
            notify(check,[_,_]) -> {ok,0};
            notify(item,[_,_,_,_]) -> {ok,0};
            notify(stop,_) -> stopped;
            notify(_,L) -> {sent,L}.

            dispatch(A,I,1,C,F,_R) ->
                P = prepare(A,I,8,C),
                put(last,P),
                ?MODULE:notify(F,[A,1,I,C]);
            dispatch(A,I,2,C,F,R) ->
                P = prepare(A,I,9,C),
                put(last,P),
                case ?MODULE:notify(R,[I,P]) of
                    {ok,0} -> ?MODULE:notify(F,[A,2,I,C]);
                    E -> E
                end;
            dispatch(A,I,3,C,F,_R) ->
                case ?MODULE:notify(F,[A,3,I,C]) of
                    {ok,0} ->
                        #spec{types=T} = ?MODULE:info(A),
                        K = case keys(T,I) of
                                [H] -> H;
                                L -> list_to_tuple(L)
                            end,
                        drop({A,K}), {done,0};
                    E -> E
                end;
            dispatch(A,I,V,C,F,R) ->
                prepare(A,I,C,R), ?MODULE:notify(F,[A,V,I,C]).
            prepare(A,I,C,R) -> {A,I,C,R}.
            keys([],I) -> I;
            keys(T,I) -> T ++ I.
            drop(V) -> put(last,V).

            examine(Id,Row) ->
                K = element(1,Row),
                #spec{field=P,types=T,start=B} = ?MODULE:info(K),
                if is_integer(P) ->
                        New = build(Row,B),
                        V = element(P,New),
                        D = if B == 0 -> 7;
                               true -> 1 + B - length(T)
                            end,
                        handle(K,Id,New,Row,D,P,V);
                   true -> skip
                end.
            build({_,L},_) -> list_to_tuple(L).
            handle(A,I,N,R,D,P,42) ->
                case lists:member(unset,tuple_to_list(N)) of
                    true -> skip;
                    false ->
                        prepare(A,I,P,10),
                        X = update([{P,10}],D,R),
                        drop(X),
                        skip
                end;
            handle(_,_,_,_,_,_,_) -> skip.
            update(V,D,R) -> {V,D,R}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projected_lists.erl"));
        if (!Body("examine").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 6)
            || Body("handle").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("dispatch").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongConsumedListRoots);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDisjointResponses = "Keep the call result until all failing tuple projections are checked and allocate only on the accepted branch.";

    private static void VerifyDisjointResponses()
    {
        const string source = """
            -module(response_paths).
            -export([recover/1,accept/2,select/1,inspect/1,allow/2,apply_pair/2,read/1,read/2,wrap/1,relay/2,consume/1]).
            read(X) -> X.
            read(A,B) when is_boolean(B) -> A;
            read(_, [X]) -> X;
            read(_,X) -> X.
            wrap(X) -> {wrapped,X}.
            consume(X) -> X.
            relay(X,Y) -> {X,Y}.
            recover(X) ->
                case read(X) of
                    yes -> {done,wrap(X)};
                    {bad,{exists,V}} -> {done,V};
                    Other -> Other
                end.
            accept(X,Y) ->
                case read(X,Y) of
                    yes -> yes;
                    {bad,{duplicate,X}} -> yes;
                    Other -> Other
                end.
            inspect(X) when is_atom(X) ->
                case ?MODULE:read(X) of
                    absent -> absent;
                    V -> case ?MODULE:wrap(V) of
                             {Root,_} -> {done,Root};
                             no -> absent
                         end
                end.
            select(P) when is_pid(P) ->
                case process_info(P,group_leader) of
                    {group_leader,G} -> ?MODULE:consume(G);
                    undefined -> undefined
                end;
            select(A) when is_atom(A) -> ?MODULE:consume(A).
            allow(A,B) ->
                case B of
                    true -> ok;
                    false -> ok;
                    Bad -> exit({wrong,{?MODULE,allow,[A,Bad]}})
                end,
                case ?MODULE:read(A,B) of
                    remote -> ?MODULE:relay(A,B);
                    {remote,only} -> ?MODULE:relay(A,B);
                    Local -> Local
                end.
            apply_pair(X,Y) when is_list(X),is_list(Y) ->
                case ?MODULE:read(X,Y) of
                    ok -> ok;
                    {bad,V} -> erlang:error({invalid,V},[X,Y])
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "response_paths.erl"));
        if (!Body("inspect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("accept").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("allow").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("allow").Any(op => Opcode(op) == IsBoolean)
            || !Body("select").Any(op => Opcode(op) == IsTuple)
            || !Body("apply_pair").Any(op => Opcode(op) == IsTuple)
            || !Body("recover").Any(op => Opcode(op) == TrimFrame)
            || !Body("accept").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongDisjointResponses);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongQueuedPairInputs = "Retain the original response across compensation and require closed pair inputs before omitting shape tests.";

    private static void VerifyQueuedPairInputs()
    {
        const string source = """
            -module(queue_rows).
            -export([run/2, stage/2]).
            run(M,K) -> cycle(maps:to_list(M),[],[],[],K).

            cycle([],Q,_Seen,Out,_K) -> finish(Q,Out,false);
            cycle(L,Q,S,O,K) ->
                {More,Queue} = drain(L,Q,[],S,K),
                case inspect(Queue,O) of
                    {ready,V,New,Acc} -> cycle(More,New,[V],Acc,K);
                    {rejected,R,New} -> finish(New,O,R)
                end.

            drain([{V,Needs}|T],Q,A,S,K) ->
                case Needs -- S of
                    [] ->
                        Id = request(V,K),
                        Next = store_id(Id,V,Q),
                        drain(T,Next,A,S,K);
                    Rest ->
                        Updated = [{V,Rest}|A],
                        drain(T,Q,Updated,S,K)
                end;
            drain([],Q,A,_S,_K) -> {A,Q}.

            request(V,K) -> {V,K}.
            store_id(Id,V,Q) -> [{V,Id}|Q].
            inspect([],_) -> exit(stalled);
            inspect([{V,{V,pass}}|Q],O) -> {ready,V,Q,[V|O]};
            inspect([{V,_}|Q],_) -> {rejected,{failed,V},Q}.
            finish(Q,O,R) -> {Q,O,R}.

            stage(A,Mode) ->
                case initial(A) of
                    proceed when Mode =/= [] ->
                        K = project(A),
                        case attempt(K,Mode) of
                            completed -> completed;
                            {failed,R} ->
                                compensate(K),
                                {failed,R}
                        end;
                    Else -> Else
                end.
            initial(skip) -> skipped;
            initial(_) -> proceed.
            project(fail) -> error(projection);
            project(A) -> {key,A}.
            attempt(_,pass) -> completed;
            attempt(_,reject) -> {failed,detail};
            attempt(_,invalid) -> {alien,detail};
            attempt(_,bad) -> broken.
            compensate({key,crash}) -> error(cleanup);
            compensate(_) -> ignored.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "queue_rows.erl"));
        if (!Body("cycle").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("drain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 6)
            || !Body("stage").Any(op => Opcode(op) == IsTuple)
            || Body("drain").Any(op => Opcode(op) == TestArity)
            || Body("cycle").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongQueuedPairInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOutcomeRowFields = "Join response fields by arity and keep the improper generator check when a list escapes.";

    private static void VerifyOutcomeRowFields()
    {
        const string source = """
            -module(outcome_paths).
            -export([act/3, unchecked/1]).
            act(Key,Data,Mode) when is_atom(Key) -> act([Key],Data,Mode);
            act(Keys,Data,Mode) when is_list(Keys) ->
                Options = #{data => Data, mode => Mode},
                case gather(Keys,[],#{},[],[],Options) of
                    {ready,Map,_Flags,Values} when Mode =:= async ->
                        Id = fresh(),
                        launch(maps:to_list(Map),Id,[],Values,Data);
                    {ready,Map,_Flags,Values} when Mode =:= sync ->
                        0 = map_size(Map),
                        {done,lists:reverse(Values)};
                    {failed,Problem,Values} ->
                        _ = [release(V) || V <- Values],
                        {failed,Problem}
                end.
            gather([],_,M,_,Values,_) -> {ready,M,[],Values};
            gather([fail|_],_,_,_,Values,_) -> {failed,refused,Values};
            gather([full|_],_,M,_,Values,_) -> {ready,M#{busy => true},[],Values};
            gather([H|T],A,M,B,Values,O) -> gather(T,A,M,B,[H|Values],O).
            fresh() -> initial.
            launch(_,_,_,Values,Data) -> drain(Data,Values,false).
            release(explode) -> erlang:error(release_failure);
            release(_) -> done.
            unchecked(Values) -> _ = [release(V) || V <- Values], done.
            size_of(Q) -> length(Q).
            get_response([V],_,_) -> V;
            get_response(_,_,_) -> none.
            turn(Q,Items) ->
                case get_response(Q,infinity,true) of
                    {{reply,ok},Key,Next} -> {ready,Key,Next,[Key|Items]};
                    {{reply,{error,{seen,Key}}},Key,Next} -> {ready,Key,Next,Items};
                    {{reply,{error,Why}},Key,Next} -> {failed,{Key,Why},Next};
                    {{error,{Reason,_Ref}},_Key,_Next} -> exit(Reason);
                    none -> exit(no_response)
                end.
            drain(Q,Items,Problem) ->
                case size_of(Q) of
                    0 when Problem =:= false -> {done,lists:reverse(Items)};
                    0 ->
                        _ = [release(V) || V <- Items],
                        {failed,Problem};
                    _ ->
                        case turn(Q,Items) of
                            {ready,_Item,Next,New} -> drain(Next,New,Problem);
                            {failed,Why,Next} -> drain(Next,Items,Why)
                        end
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "outcome_paths.erl"));
        if (!Body("act").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("turn").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("drain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("act").Any(op => Opcode(op) == SelectTupleArity)
            || !Body("turn").Any(op => Opcode(op) == SelectValue)
            || !Body("drain").Any(op => Opcode(op) == Swap)
            || Body("-act/3-lc$^0/1-0-").Any(op => Opcode(op) == TailExternalCall)
            || !Body("-unchecked/1-lc$^0/1-0-").Any(op => Opcode(op) == TailExternalCall))
        {
            throw new InvalidOperationException(WrongOutcomeRowFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecursiveMapInputs = "Require closed map inputs and keep aliases and repeated variables across nested recursive calls.";

    private static void VerifyRecursiveMapInputs()
    {
        const string source = """
            -module(threaded_rows).
            -export([dispatch/3]).
            dispatch(Tasks,unset,_) -> step(Tasks,[],#{},[],[],#{});
            dispatch(Tasks,Mode,Setting) ->
                Params = #{settings => Setting, gate => Mode},
                step(Tasks,[],#{},[],[],Params).

            step([K | T],Opt,Map,Queue,Done,P) when is_map_key(K,Map) ->
                step(T,Opt,Map,[K | Queue],Done,P);
            step([K | T],Opt,Map,Queue,Done,P) when is_atom(K) ->
                case active(K) of
                    false ->
                        case lookup_task(K) of
                            {found,Id} ->
                                case schedule(Id,K,Map,Queue,Done,P) of
                                    {next,M,Q,D} -> step(T,Opt,M,Q,D,P);
                                    Other -> Other
                                end;
                            {miss,{absent,_} = Why} ->
                                case lists:member(K,Opt) of
                                    true -> step(T,Opt,Map,Queue,Done,P);
                                    false -> {stop,{K,Why},Done}
                                end;
                            {miss,Why} -> {stop,{K,Why},Done}
                        end;
                    true -> step(T,Opt,Map,Queue,Done,P)
                end;
            step([],_Opt,M,Q,D,_P) -> {next,M,Q,D}.

            schedule(Id,K,M,Q,D,P) ->
                #{settings := Setting,gate := Mode} = P,
                {field,Tasks} = attr(Id,tasks),
                {field,Optional} = attr(Id,optional),
                {field,Delay} = attr(Id,delay),
                case step(Tasks,Optional,M,[],D,P) of
                    {next,M1,Q1,D1} when Q1 =:= [], Mode =:= now orelse Delay =:= [] ->
                        case perform(K,Setting) of
                            done -> {next,M1,Q,[K | D1]};
                            {reject,{duplicate,K}} -> {next,M1,Q,D1};
                            {reject,Cause} -> {stop,{K,Cause},D1}
                        end;
                    {next,M1,Q1,D1} -> {next,M1#{K => Q1},[K | Q],D1};
                    Other -> Other
                end.

            active(badtest) -> unknown;
            active(skip) -> true;
            active(_) -> false.

            lookup_task(badlookup) -> broken;
            lookup_task(optional) -> {miss,{absent,42}};
            lookup_task(denied) -> {miss,forbidden};
            lookup_task(K) -> {found,K}.

            attr(root,tasks) -> {field,[optional,leaf]};
            attr(root,optional) -> {field,[optional]};
            attr(failed,tasks) -> {field,[denied]};
            attr(badfield,optional) -> broken;
            attr(leaf,delay) -> {field,later};
            attr(_,_) -> {field,[]}.

            perform(K,duplicate) -> {reject,{duplicate,K}};
            perform(_,different) -> {reject,{duplicate,other}};
            perform(_,invalid) -> {bad,shape};
            perform(_,_) -> done.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "threaded_rows.erl"));
        if (!Body("step").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 8)
            || !Body("schedule").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 10)
            || !Body("schedule").Any(op => Opcode(op) == GetMapElements)
            || Body("step").Count(op => Opcode(op) == SelectValue) != 2
            || Body("step").Count(op => Opcode(op) == CaseEnd) != 2)
        {
            throw new InvalidOperationException(WrongRecursiveMapInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedEntryValues = "Retire incoming values only when both success and exception handlers are independent of them.";

    private static void VerifyProtectedEntryValues()
    {
        const string source = """
            -module(protected_values).
            -export([send/1,lookup/2,unwrap/2,safe/2,relay/1,keep/2,collision/2,convert/2,consume/1,clock/1,seed/0]).
            send(X) -> try ?MODULE:convert(task,X) catch exit:Why -> {down,Why} end.
            lookup(A,B) -> try ?MODULE:convert(A,B) of V -> {value,V} catch _:_ -> none end.
            unwrap(A,B) -> try ?MODULE:convert(A,B) catch throw:T -> T end.
            safe(A,B) -> try ?MODULE:convert(A,B) catch error:badarg -> [] end.
            relay(X) -> try consume(X) of V -> V catch _:_ -> {error,refused} end.
            keep(A,B) -> try ?MODULE:convert(A,B) catch exit:_ -> B end.
            collision(A,B) -> try ?MODULE:convert(A,B) catch exit:B -> yes end.
            convert(task,X) -> consume(X);
            convert(throw,X) -> throw(X);
            convert(leave,X) -> exit(X);
            convert(fixed,_) -> exit(fixed);
            convert(bad,X) -> error(X);
            convert(_,X) -> X.
            consume(stop) -> exit(stopped);
            consume(no) -> error(no);
            consume(X) -> X.
            clock(Unit) ->
                try erlang:convert_time_unit(1,native,Unit) of _ -> [] catch error:_ -> invalid end.
            seed() ->
                A = task,
                B = {fixed,1},
                try ?MODULE:convert(A,B) catch error:_ -> [] end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_values.erl"));
        if (!Body("send").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("lookup").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("safe").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("unwrap").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("relay").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("clock").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("seed").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("keep").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("collision").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("send").Any(op => Opcode(op) == Raise)
            || !Body("safe").Any(op => Opcode(op) == Raise)
            || Body("lookup").Any(op => Opcode(op) == Raise))
        {
            throw new InvalidOperationException(WrongProtectedEntryValues);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongResidualClosureNames = "Erasing Core identifiers must preserve nested postorder and keep the no_inline path independent.";

    private static void VerifyResidualClosureNames()
    {
        const string source = """
            -module(residual_fun).
            -export([wrap/1,select/1,combine/2,call/2]).
            -compile(inline).
            wrap(X) -> fun(Y) -> fun(Z) -> {X,Y,Z} end end.
            select(N) when is_integer(N) -> call(fun(X) -> X end,N).
            combine(_,skip) -> none;
            combine(X,Y) -> call(fun(V) -> {X,V} end,Y).
            call(F,V) when is_function(F,1) -> F(V);
            call(_,V) -> {ignored,V}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "residual_fun.erl"));
        object original = Code(CodeGeneration.CompileBeamModule(
            source.Replace("-compile(inline).", "-compile(no_inline).", StringComparison.Ordinal),
            "residual_fun.erl"
        ));
        var retained = Items(original, "Functions").Select(item => (string)Property(item, "Name")).ToArray();
        if (Body("-wrap/1-anonymous-0-").Length == 0 || Body("-wrap/1-anonymous-1-").Length == 0
            || Body("-combine/2-anonymous-0-").Length == 0
            || !retained.Contains("-wrap/1-fun-0-") || !retained.Contains("-wrap/1-fun-1-")
            || !retained.Contains("-combine/2-fun-0-"))
        {
            throw new InvalidOperationException(WrongResidualClosureNames);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCombinedInlineOptions = "Only the automatic inliner discards the callback identity and a closed tail argument needs no frame.";

    private static void VerifyCombinedInlineOptions()
    {
        const string source = """
            -module(mixed_callbacks).
            -export([invoke/2,hold/2]).
            -compile([{inline,[helper/1]},inline]).
            invoke(A,B) when is_integer(A) -> deliver(A,fun(X) -> X end,B).
            hold(A,B) -> deliver(A,fun(X) -> {A,X} end,B).
            deliver(skip,_,_) -> ignored;
            deliver(A,F,B) when is_function(F,1) -> {helper(A),F(B)}.
            helper(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mixed_callbacks.erl"));
        object targeted = Code(CodeGeneration.CompileBeamModule(
            source.Replace("},inline]).", "}]).", StringComparison.Ordinal),
            "mixed_callbacks.erl"
        ));
        var names = Items(targeted, "Functions").Select(item => (string)Property(item, "Name")).ToArray();
        if (Body("-invoke/2-anonymous-0-").Length == 0 || Body("-hold/2-anonymous-0-").Length == 0
            || !names.Contains("-invoke/2-fun-0-") || !names.Contains("-hold/2-fun-0-")
            || Body("invoke").Any(op => Opcode(op) == Allocate || Opcode(op) == AllocateHeap || Opcode(op) == Swap))
        {
            throw new InvalidOperationException(WrongCombinedInlineOptions);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConsArityFolds = "Keep arity dispatch, live tails and the exact result alternatives of the recursive lookup.";

    private static void VerifyConsArityFolds()
    {
        const string source = """
            -module(tagged_folds).
            -export([count/1,names/2,empty/1,present/2,seek/2,fetch/2]).
            count([{a,M}]) -> map_size(M);
            count([{a,M}|T]) -> map_size(M) + count(T);
            count([{b,M,_}|T]) -> map_size(M) + count(T).
            names([{a,M}], A) -> maps:keys(M) ++ A;
            names([{a,M}|T], A) -> names(T,maps:keys(M) ++ A);
            names([{b,M,_}|T], A) -> names(T,maps:keys(M) ++ A).
            empty([{a,M}|T]) ->
                S = map_size(M),
                if S =/= 0 -> false; T =:= [] -> true; true -> empty(T) end;
            empty([{b,M,_}|T]) ->
                S = map_size(M),
                if S =/= 0 -> false; T =:= [] -> true; true -> empty(T) end.
            present(K,[{a,M}|T]) ->
                case maps:is_key(K,M) of
                    true -> true; false when T =:= [] -> false; false -> present(K,T)
                end;
            present(K,[{b,M,_}|T]) ->
                maps:is_key(K,M) orelse present(K,T).
            seek(K,[{a,M}|T]) ->
                case maps:find(K,M) of
                    {ok,_}=R -> R; error when T =:= [] -> error; error -> seek(K,T)
                end;
            seek(K,[{b,M,A}|T]) ->
                case maps:find(K,M) of
                    {ok,F} -> {ok,F(A)}; error -> seek(K,T)
                end.
            fetch(K,T) ->
                case seek(K,T) of
                    {ok,V} -> V; error -> throw({missing,K})
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_folds.erl"));
        if (!Body("count").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("names").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("seek").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("fetch").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || new[] { "count", "names", "empty", "present", "seek" }.Any(name => Body(name).Count(op => Opcode(op) == SelectTupleArity) != 1)
            || !Body("seek").Any(op => Opcode(op) == TrimFrame)
            || Body("fetch").Any(op => Opcode(op) == CaseEnd)
            || Body("present").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongConsArityFolds);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongParallelListArguments = "Save only checked list tails and require a closed incoming lambda before using a typed call.";

    private static void VerifyParallelListArguments()
    {
        const string source = """
            -module(parallel_lists).
            -export([build/4, attach/3, unchecked/4]).
            build([],[],_,Rest) -> Rest;
            build(Ids,Terms,Render,Rest) ->
                Adapter = fun(Term) ->
                    fun(Table) -> Render(Term,[{layer,Table,Table}|Rest]) end
                end,
                Cells = collect(Ids,Terms,Adapter,#{}),
                [{layer,Cells,Cells}|Rest].

            collect([Id|Ids],[Item|Terms],G,Acc) ->
                collect(Ids,Terms,G,maps:put(Id,G(Item),Acc));
            collect([],[],_,Acc) -> Acc.

            attach([Id|Ids],[Item|Terms],Acc) ->
                attach(Ids,Terms,maps:put(Id,Item,Acc));
            attach([],_,Acc) -> Acc.

            unchecked([Id|Ids],[Item|Terms],G,Acc) ->
                unchecked(Ids,Terms,G,maps:put(Id,G(Item),Acc));
            unchecked([],[],_,Acc) -> Acc.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "parallel_lists.erl"));
        if (!Body("collect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("attach").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("collect").Any(op => Opcode(op) == CallFunTyped)
            || !Body("collect").Any(op => Opcode(op) == PutMapAssoc)
            || Body("unchecked").Any(op => Opcode(op) == CallFunTyped)
            || !Body("-build/4-fun-0-").Any(op => Opcode(op) == CallFun))
        {
            throw new InvalidOperationException(WrongParallelListArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScaledCallInputs = "Preserve integer proofs and evaluate each retry input on the selected path only.";

    private static void VerifyScaledCallInputs()
    {
        const string source = """
            -module(scaled_counts).
            -export([one/2, batch/3]).
            -compile({inline,[floor_for/1,produce/2]}).
            one(F,S) ->
                R = floor_for(S),
                begin_retry(R,F,S).
            batch(N,F,S) when is_integer(N) ->
                R = floor_for(S),
                collect(N,[],R,F,S).
            floor_for(S) -> erlang:max(width(S)*4,5).
            width(S) -> map_size(S).
            produce(_Old,R) ->
                case probe() of
                    ready -> _ = effect(check,{1,2}), done;
                    _ -> done
                end,
                result(R).
            probe() -> ready.
            effect(check,{1,2}) -> accepted.
            result(R) -> R.
            begin_retry(R,F,S) -> retry(produce(R,R),R,0,F,S).
            retry(X,R,T,F,S) when T < 3 ->
                K = F(X),
                case present(K,S) of
                    true -> retry(produce(X,R),R,T+1,F,S);
                    false -> K
                end;
            retry(X,R,_,F,S) ->
                W = trunc(R*3),
                retry(produce(X,W),W,0,F,S).
            present(K,S) -> is_map_key(K,S).
            collect(N,A,R,F,S) when N > 0 ->
                K = begin_retry(R,F,S),
                T = save(K,occupied,S),
                collect(N-1,[K|A],R,F,T);
            collect(0,A,_,_,_) -> A.
            save(K,V,S) -> maps:put(K,V,S).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "scaled_counts.erl"));
        if (!Body("one").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("batch").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("collect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("retry").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("collect").Any(op => Opcode(op) == GcBifTwo)
            || !Body("one").Any(op => Opcode(op) == BifTwo)
            || !Body("retry").Any(op => Opcode(op) == CallFun))
        {
            throw new InvalidOperationException(WrongScaledCallInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedMapAlternatives = "Keep the default rejection on an open boolean result and delay the merge until both tags have matched.";

    private static void VerifyCheckedMapAlternatives()
    {
        const string source = """
            -module(layer_ops).
            -export([push/3, maybe_cut/2, cut/2, uncertain/2, probe/2]).
            -compile(inline).
            push(K,V,[{slot,M}]) -> [{slot,maps:put(K,V,M)}];
            push(K,V,[{slot,M}|R]) -> [{slot,maps:put(K,V,M)}|maybe_cut(K,R)];
            push(K,V,R) -> [{slot,maps:put(K,V,#{})}|maybe_cut(K,R)].
            maybe_cut(K,R) ->
                case has(K,R) of true -> cut(K,R); false -> R end.
            has(K,[{slot,M}|R]) -> maps:is_key(K,M) orelse has(K,R);
            has(K,[{more,M,_}|R]) -> maps:is_key(K,M) orelse has(K,R);
            has(_,[]) -> false.
            uncertain(K,R) ->
                case probe(K,R) of true -> cut(K,R); false -> R end.
            probe(K,R) -> K orelse R.
            cut(K,[{slot,M}=A|R]) ->
                case maps:take(K,M) of
                    {_,N} -> [{slot,N}|R];
                    error -> cut_next(K,R,A)
                end;
            cut(K,[{more,M,X}=A|R]) ->
                case maps:take(K,M) of
                    {_,N} when map_size(N) =:= 0 -> R;
                    {_,N} -> [{more,N,X}|R];
                    error -> [A|cut(K,R)]
                end.
            cut_next(K,[{more,M,X}=A|R],Prev) ->
                case maps:take(K,M) of
                    {_,N} when map_size(N) =:= 0 -> combine(Prev,R);
                    {_,N} -> [Prev,{more,N,X}|R];
                    error -> [Prev,A|cut(K,R)]
                end.
            combine({slot,P},[{slot,Q}|R]) -> [maps:merge(Q,P)|R];
            combine(P,R) -> [P|R].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "layer_ops.erl"));
        if (!Body("cut").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("cut_next").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("maybe_cut").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("cut").Any(op => Opcode(op) == SelectTupleArity)
            || !Body("cut_next").Any(op => Opcode(op) == TrimFrame)
            || Body("maybe_cut").Any(op => Opcode(op) == CaseEnd)
            || !Body("uncertain").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongCheckedMapAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongKeyedListGuards = "Exact guard comparisons must retain the default, tuple fallback and the first unconsumed list element.";

    private static void VerifyKeyedListGuards()
    {
        const string source = """
            -module(entry_scans).
            -export([test/2,read/3,keep/2,all/2,flag/2,drop/2,flat/2,values/2,loose/2]).
            test(K,[E|T]) ->
                if is_atom(E), E =:= K -> found;
                   tuple_size(E) >= 1, element(1,E) =:= K -> found;
                   true -> test(K,T)
                end;
            test(_,[]) -> missing.
            read(K,[E|T],D) ->
                if is_atom(E), E =:= K -> enabled;
                   1 =< tuple_size(E), element(1,E) =:= K ->
                       case E of {_,V}->V; _->D end;
                   true -> read(K,T,D)
                end;
            read(_,[],D) -> D.
            keep(K,[E|T]) ->
                if is_atom(E), E =:= K -> {K,default};
                   tuple_size(E) >= 1, element(1,E) =:= K -> E;
                   true -> keep(K,T)
                end;
            keep(_,[]) -> missing.
            all(K,[E|T]) ->
                if is_atom(E), E =:= K -> [{K,default}|all(K,T)];
                   tuple_size(E) >= 1, element(1,E) =:= K -> [E|all(K,T)];
                   true -> all(K,T)
                end;
            all(_,[]) -> [].
            flag(K,[E|T]) ->
                if is_atom(E), E =:= K -> true;
                   tuple_size(E) >= 1, element(1,E) =:= K ->
                       case E of {_,enabled}->true; _->false end;
                   true -> flag(K,T)
                end;
            flag(_,[]) -> false.
            drop(K,[E|T]) ->
                if is_atom(E), E =:= K -> drop(K,T);
                   tuple_size(E) >= 1, element(1,E) =:= K -> drop(K,T);
                   true -> [E|drop(K,T)]
                end;
            drop(_,[]) -> [].
            flat(K,[E|T]) ->
                if is_atom(E), E =:= K -> [default|flat(K,T)];
                   tuple_size(E) >= 1, element(1,E) =:= K ->
                       case E of
                           {_,V} when is_list(V) -> V ++ flat(K,T);
                           {_,V} -> [V|flat(K,T)];
                           _ -> flat(K,T)
                       end;
                   true -> flat(K,T)
                end;
            flat(_,[]) -> [].
            values(K,[E|T]) ->
                if is_atom(E), E =:= K -> [default|values(K,T)];
                   tuple_size(E) >= 1, element(1,E) =:= K ->
                       case E of {_,V} -> [V|values(K,T)]; _ -> values(K,T) end;
                   true -> values(K,T)
                end;
            values(_,[]) -> [].
            loose(K,[E|T]) ->
                if is_atom(E), E =:= K -> found;
                   tuple_size(E) >= 1, element(1,E) == K -> found;
                   true -> loose(K,T)
                end;
            loose(_,[]) -> missing.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "entry_scans.erl"));
        if (!Body("values").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("all").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("flat").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("drop").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || new[] { "test", "read", "flag", "keep" }.Any(name => Body(name).Any(op => Opcode(op) == Allocate))
            || !Body("test").Any(op => Opcode(op) == ExactNotEqualTest)
            || !Body("read").Any(op => Opcode(op) == TestArity)
            || !Body("loose").Any(op => Opcode(op) == NumericEqualTest))
        {
            throw new InvalidOperationException(WrongKeyedListGuards);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConsHeadPaths = "Share only equivalent continuations and keep tuple replacement after both guards.";

    private static void VerifyConsHeadPaths()
    {
        const string source = """
            -module(cons_heads).
            -export([route/2, swap/2, mark/2, splice/1]).
            route(A,[{times,N}|T]) -> route(times(N,A),T);
            route(A,[{add,N}|T]) -> route(add(N,A),T);
            route(A,[{drop,N}|T]) -> route(drop(N,A),T);
            route(A,[]) -> A.
            add(N,A) -> A+N.
            times(N,A) -> A*N.
            drop(N,A) -> A-N.

            splice([H|T]) when is_list(H) -> H ++ splice(T);
            splice([H|T]) -> [H|splice(T)];
            splice([]) -> [].

            swap([{K,V}|T],X) ->
                if is_atom(X), X =:= K -> emit(V,ready);
                   tuple_size(X) >= 1, element(1,X) =:= K -> pack(setelement(1,X,V));
                   true -> swap(T,X)
                end;
            swap([],X) -> X.

            mark([{K,V}|T],X) ->
                if is_atom(X), X =:= K -> emit(V,held);
                   tuple_size(X) >= 1, element(1,X) =:= K ->
                       case X of
                           {_,locked} -> emit(V,held);
                           {_,open} -> emit(V,free);
                           _ -> emit(V,free)
                       end;
                   true -> mark(T,X)
                end;
            mark([],X) -> X.
            emit(A,B) -> {tag,A,B}.
            pack(T) -> {tuple,T}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cons_heads.erl"));
        if (!Body("swap").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("splice").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("route").Any(op => Opcode(op) == SelectValue)
            || Body("mark").Any(op => Opcode(op) == Allocate)
            || !Body("mark").Any(op => Opcode(op) == ExactNotEqualTest))
        {
            throw new InvalidOperationException(WrongConsHeadPaths);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongForwardedKeyColumns = "Infer pair elements through closed list producers only and keep unchecked entry failures.";

    private static void VerifyForwardedKeyColumns()
    {
        const string source = """
            -module(pair_cursors).
            -export([rewrite/2, unchecked/1]).
            rewrite(Entries,Items) ->
                Pairs = [{reduce(P),V} || {P,V} <- Entries],
                drive(compact(Pairs),Items).

            reduce({K,on}) -> K;
            reduce(invalid) -> erlang:error(invalid_rule);
            reduce(Value) -> Value.

            compact([{K,V}|T]) -> [{K,V}|runs(K,T)];
            compact([]) -> [].

            runs(Prev,[{K,V}|T]) ->
                if Prev =:= K -> runs(Prev,T);
                   true -> [{K,V}|runs(K,T)]
                end;
            runs(_,[]) -> [].

            unchecked([{K,V}|T]) -> [{K,V}|runs_unchecked(K,T)];
            unchecked([]) -> [].
            runs_unchecked(Prev,[{K,V}|T]) ->
                if Prev =:= K -> runs_unchecked(Prev,T);
                   true -> [{K,V}|runs_unchecked(K,T)]
                end;
            runs_unchecked(_,[]) -> [].

            drive([{Rule,Value}|T],Xs) -> drive(T,choose(Rule,Value,Xs));
            drive([],Xs) -> Xs.

            choose(Rule,Value,Xs) ->
                if is_atom(Rule) -> scan(Rule,Rule,Value,Xs);
                   tuple_size(Rule) >= 1 -> scan(element(1,Rule),Rule,Value,Xs);
                   true -> Xs
                end.

            scan(Key,Rule,Value,[H|T]) ->
                if is_atom(H), H =:= Key -> finish(Key,Rule,H,Value,T);
                   tuple_size(H) >= 1, element(1,H) =:= Key -> finish(Key,Rule,reduce(H),Value,T);
                   true -> [H|scan(Key,Rule,Value,T)]
                end;
            scan(_,_,_,[]) -> [].

            finish(Key,Rule,Found,Value,T) ->
                if Rule =:= Found -> [Value|remove_one(Key,T)];
                   true -> [Found|T]
                end.

            remove_one(Key,T) -> lists:delete(Key,T).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_cursors.erl"));
        if (!Body("scan").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("drive").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("compact").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("finish").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("scan").Count(op => Opcode(op) == Swap) != 2
            || Body("compact").Any(op => Opcode(op) == IsTuple)
            || !Body("unchecked").Any(op => Opcode(op) == IsTuple)
            || !Body("runs_unchecked").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongForwardedKeyColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStructuralMapProof = "Test open map arguments before each update and reserve only live fields on closed collection paths.";

    private static void VerifyStructuralMapProof()
    {
        const string source = """
            -module(map_inputs).
            -export([partition/2, collect/2, reduce/1, step/2, unsafe/3]).
            partition(Source,Choices) ->
                {Buckets,Outside} = walk(Source,#{C => [] || C <- Choices},[]),
                {[lists:reverse(map_get(C,Buckets)) || C <- Choices],lists:reverse(Outside)}.
            walk([X|Xs],S,Other) ->
                if is_atom(X) ->
                    case is_map_key(X,S) of
                        true -> walk(Xs,put_value(X,X,S),Other);
                        false -> walk(Xs,S,[X|Other])
                    end;
                   tuple_size(X) >= 1 ->
                    K = element(1,X),
                    case is_map_key(K,S) of
                        true -> walk(Xs,put_value(K,X,S),Other);
                        false -> walk(Xs,S,[X|Other])
                    end;
                   true -> walk(Xs,S,[X|Other])
                end;
            walk([],S,Other) -> {S,Other}.
            put_value(K,V,M) -> M#{K := [V|map_get(K,M)]}.
            unsafe(K,V,M) -> M#{K := [V|map_get(K,M)]}.
            collect([X|Xs],A) ->
                if is_atom(X) -> collect(Xs,remember(X,A));
                   tuple_size(X) >= 1 -> collect(Xs,remember(element(1,X),A));
                   true -> collect(Xs,A)
                end;
            collect([],A) -> A.
            remember(K,A) -> [K|A].
            reduce(Items) ->
                lists:foldr(fun({K,V},A) -> A#{K=>V};
                               (E,A) when 1 =< tuple_size(E) -> maps:remove(element(1,E),A);
                               (K,A) when is_atom(K) -> A#{K=>present};
                               (_,A) -> A
                            end, #{}, Items).
            step({K,V},A) -> A#{K=>V};
            step(E,A) when 1 =< tuple_size(E) -> maps:remove(element(1,E),A);
            step(K,A) when is_atom(K) -> A#{K=>present};
            step(_,A) -> A.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "map_inputs.erl"));
        if (!Body("walk").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("collect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || Body("put_value").Any(op => Opcode(op) == IsMap)
            || !Body("put_value").Any(op => Opcode(op) == PutMapExact)
            || !Body("unsafe").Any(op => Opcode(op) == IsMap)
            || Body("-reduce/1-fun-0-").Any(op => Opcode(op) == Allocate)
            || Body("reduce").Any(op => Opcode(op) == AllocateHeap)
            || Body("-reduce/1-fun-0-").Count(op => Opcode(op) == IsMap) != 2
            || Body("step").Count(op => Opcode(op) == IsMap) != 2)
        {
            throw new InvalidOperationException(WrongStructuralMapProof);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedReferenceWait = "Keep the fresh receive reference live until a matching message, timeout or skipped wait.";

    private static void VerifyProtectedReferenceWait()
    {
        const string source = """
            -module(ticket_flow).
            -export([submit/5,prepare/5,start/2,finish/4,clean/2]).
            submit(Owner,Manager,Flag,Payload,Mode) ->
                Ticket = make_ref(),
                Params = ?MODULE:prepare(options,[{caller,self()}],Mode,test,5),
                case ?MODULE:start(Manager,#{token=>Ticket,task=>{run,[Owner,Ticket,Payload,Params]},flag=>Flag}) of
                    {started,_} ->
                        try
                            receive
                                {ready,Ticket,Client} -> ?MODULE:finish(Client,Owner,Payload,Params)
                            after 50 -> error(expired)
                            end
                        catch
                            error:{badmatch,{failed,Reason}} -> {failed,Reason};
                            error:expired ->
                                ?MODULE:clean(Manager,Ticket),
                                {failed,late}
                        end;
                    Other -> Other
                end.
            prepare(options,[{caller,P}],X,test,5) when P =:= self() -> X.
            start(reject,_) -> denied;
            start(slow,_) -> {started,slow};
            start(P,#{token:=T,task:={run,[owner,T,msg,_]},flag:=true}) ->
                self() ! {ready,T,P},
                {started,P}.
            finish(_,_,_,fail) -> error({badmatch,{failed,no}});
            finish(_,_,_,panic) -> error(unexpected);
            finish(_,_,_,cancel) -> throw(stop);
            finish(Client,O,V,M) -> {Client,O,V,M}.
            clean(M,T) when is_reference(T) -> put(cleaned,M).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "ticket_flow.erl"));
        if (!Body("submit").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 6)
            || Body("submit").Count(op => Opcode(op) == ReceiveMarkerReserve) != 1
            || Body("submit").Count(op => Opcode(op) == ReceiveMarkerBind) != 1
            || Body("submit").Count(op => Opcode(op) == ReceiveMarkerUse) != 1
            || Body("submit").Count(op => Opcode(op) == ReceiveMarkerClear) != 3
            || !Body("submit").Any(op => Opcode(op) == TryCase)
            || !Body("submit").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongProtectedReferenceWait);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedLookupExits = "Keep mismatch and exception exits distinct and limit the protected region to the lookup.";

    private static void VerifyProtectedLookupExits()
    {
        const string source = """
            -module(protected_choices).
            -export([lookup/1, operate/1, fields/2, acquire/1, resume/2]).
            seek(K,L) -> lists:keyfind(K,2,L).
            lookup(L) ->
                try seek(root,L) of
                    {{item,A},_,_} -> {found,A};
                    _ -> {miss,absent}
                catch _:_ -> {miss,absent}
                end.
            operate(L) when is_list(L) ->
                {Id,_,_} = seek(root,L),
                check(L,Id),
                done(L,Id).
            check(_,forbidden) -> throw(blocked);
            check(_,_) -> pass.
            done(_,Id) -> {done,Id}.

            fields(S,A={edge,_}) ->
                try
                    {row,#{payload:={spec,read,[_,X]}}} = source(S,{box,A}),
                    {field,X}
                catch _:_ -> invalid
                end.
            source(fail,_) -> exit(failed);
            source(S,{box,{edge,V}}) -> {row,#{payload=>{spec,S,V}}}.
            acquire(L) ->
                case lookup(L) of
                    {found,A} -> fields(read,A);
                    {miss,absent} -> unknown
                end.

            resume(L,N) ->
                case lookup(L) of
                    {found,A} ->
                        try stop(L) of
                            yes ->
                                C = step(N),
                                send_result(L,A,C)
                        catch
                            error:_Reason ->
                                C = step(N),
                                send_result(L,A,C)
                        end;
                    {miss,R} -> {miss,R}
                end.
            stop([{_,_,throw_it}|_]) -> throw(failed);
            stop([{_,_,exit_it}|_]) -> exit(stopped);
            stop([{_,_,crash}|_]) -> error(problem);
            stop([{_,_,unexpected}|_]) -> no;
            stop(_) -> yes.
            step(N) -> N+2.
            send_result(_,A,C) -> {A,C}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_choices.erl"));
        if (!Body("lookup").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("operate").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("resume").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("fields").Any(op => Opcode(op) == TryEnd)
            || !Body("acquire").Any(op => Opcode(op) == SelectValue)
            || Body("resume").Count(op => Opcode(op) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongProtectedLookupExits);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSingletonMapBranches = "Retain the selector through the last failing comparison and allocate both sibling values before constructing the map.";

    private static void VerifySingletonMapBranches()
    {
        const string source = """
            -module(optional_routes).
            -export([enabled/1, change/1, prepare/1, join/3, route/2]).
            read(_,_,unset,F,_,_) -> F();
            read(_,_,V,_,_,_) -> V.
            enabled(X) -> missing =/= read(k,flag,X,fun() -> missing end,source,4).
            change(X) ->
                {_Unused,A,B,_Other} = read(k,value,X,fun() -> none end,source,5),
                case select(A,B,X) of
                    {found,{U,V}} ->
                        {_First,_Second,Out} = finish(V,U,X),
                        Out;
                    Error={failed,_} -> Error
                end.
            select(bad,B,_) -> {found,B};
            select(fail,B,_) -> {failed,B};
            select(A,B,_) -> {found,{A,B}}.
            finish(invalid,_,_) -> wrong;
            finish(V,U,X) -> {one,two,{V,U,X}}.
            prepare([A,B]) ->
                effect(stage,start),
                Meta = #{color=>blue,mode=>some},
                Row = case enabled(B) of
                    false -> [make(_Who=self(),A,B)];
                    _ -> []
                end,
                {ready,{Meta,Row}}.
            effect(X,Y) -> {X,Y}.
            make(Who,A,B) -> {Who,A,B}.
            lookup(K,L) -> lists:keyfind(K,1,L).
            join(L,X,Y) ->
                case lookup(slot,L) of
                    {_,_,busy,_} -> {no,again};
                    false ->
                        Entry = make(L,X,Y),
                        case install(L,Entry) of
                            {done,_Status} -> {ready,L};
                            {failed,Why} -> {failed,Why}
                        end
                end.
            install(_,{_,_,R}) -> R.
            route(L,C) ->
                case unique(L) of
                    {one,{A,B}} -> make(A,B,C);
                    {other,empty} ->
                        effect(token,#{id=>{marker,L},leaves=>{scope,kind,[L,C]},fixed=>yes})
                end.
            unique(L) ->
                case rows(L) of
                    [{A,B}] -> {one,{A,B}};
                    [] -> {other,empty};
                    [_,_|_] -> {other,many}
                end.
            rows([]) -> [];
            rows([A|R]) -> [{A,idx}|rows(R)].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "optional_routes.erl"));
        if (!Body("prepare").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("join").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("unique").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("change").Any(op => Opcode(op) == TrimFrame)
            || !Body("route").Any(op => Opcode(op) == PutMapAssoc)
            || !Body("route").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongSingletonMapBranches);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordFilterProjections = "Keep both sibling projections ahead of the nested tag check and preserve wildcard guard exits.";

    private static void VerifyRecordFilterProjections()
    {
        const string source = """
            -module(filtered_pairs).
            -export([select/1, single/1, route/4, malformed/1]).
            -record(cell,{label,amount}).
            -record(query,{label,amount}).

            rows(normal) ->
                [malformed,{{link,{cell,blue,2}},one,live,a},
                 {{link,{cell,blue,3}},two,live,b},{{link,{other,blue,2}},wrong,live,c},
                 {{link,short},tiny,live,d},{{link,{cell,blue,2}},hidden,dead,e}];
            rows(bad) -> [ignored|broken].

            select(#query{label=L,amount=N}) ->
                [{Id,C} || {{link,C},Id,live,_} <- rows(normal),
                           L == all orelse C#cell.label == L,
                           N == all orelse C#cell.amount == N].

            malformed(#query{label=L,amount=N}) ->
                [{Id,C} || {{link,C},Id,live,_} <- rows(bad),
                           L == all orelse C#cell.label == L,
                           N == all orelse C#cell.amount == N].

            single(Q) ->
                case select(Q) of
                    [{Id,Cell}] -> {hit,{Id,Cell}};
                    [] -> {miss,empty};
                    [_,_|_] -> {miss,several}
                end.

            resolve(Q,Default) ->
                case single(Q) of
                    {hit,{Id,_Cell}} -> {hit,Id};
                    {miss,empty} -> use_default(Q,Default);
                    {miss,Reason} -> {miss,Reason}
                end.

            use_default(_,unavailable) -> absent;
            use_default(_,Default) -> {hit,Default}.

            route(Mode=direct,_,Arg,Opt) ->
                finish(Mode,base,raw,Arg,Opt);
            route(Mode=lookup,Q=#query{},Arg,Opt) ->
                case resolve(Q,Opt) of
                    {hit,Id} -> finish(Mode,Id,found,Arg,Opt);
                    Other -> Other
                end.

            finish(M,Id,K,A,O) -> {M,Id,K,A,O}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "filtered_pairs.erl"));
        if (!Body("select").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("single").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("resolve").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("-select/1-lc$^0/1-0-").TakeWhile(op => Opcode(op) != IsTaggedTuple).Count(op => Opcode(op) == GetTupleElement) != 2
            || Body("-select/1-lc$^0/1-0-").Count(op => Opcode(op) == ExactNotEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongRecordFilterProjections);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProducerBodyMatch = "Separate rejected generator rows, failed body matches and non-list tails.";

    private static void VerifyProducerBodyMatch()
    {
        const string source = """
            -module(source_probe).
            -export([read/2,kind/1,value/2,check/1]).
            read(T,K) ->
                S = [{allowed,[{is,K}],other}],
                L = [begin {A,B}=V, {Name,A,B} end || {Name,V} <- ?MODULE:value(T,S)],
                case L =:= [] of true -> missing; false -> {found,L} end.
            value(T,[{allowed,[{is,key}],other}]) -> T.
            kind(X) ->
                case ?MODULE:check(X) of
                    true ->
                        case ?MODULE:check(a) of
                            true -> alpha;
                            false -> case ?MODULE:check(b) of true -> beta; false -> gamma end
                        end;
                    false -> absent
                end.
            check(a) -> false;
            check(b) -> get(flag);
            check(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "source_probe.erl"));
        if (!Body("-read/2-lc$^0/1-0-").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("read").Any(op => Opcode(op) == AllocateHeap)
            || !Body("-read/2-lc$^0/1-0-").Any(op => Opcode(op) == BadMatch)
            || Body("kind").Count(op => Opcode(op) == SelectValue) != 3)
        {
            throw new InvalidOperationException(WrongProducerBodyMatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedFieldEffects = "Preserve equality guards, short-circuit exits and field checks across successive calls.";

    private static void VerifyCheckedFieldEffects()
    {
        const string source = """
            -module(field_checks).
            -export([guarded/2, plain/2, clear/1, use/2, revise/2, either/2, both/2, repeated/2]).
            -record(row,{one,two,three,four}).
            guarded(#row{two=S},{A,B,_}=Key) when is_atom(A),is_atom(B) -> pair(S,Key).
            plain(S,{A,B,_}=Key) when is_atom(A),is_atom(B) -> pair(S,Key);
            plain(S,I) when is_integer(I) -> pair(S,I).
            repeated(#row{one=S},{A,A,_}=Key) when is_atom(A),is_atom(A) -> pair(S,Key).
            clear(#row{one=A,two=B,three=C,four=D}) ->
                true=check(C),
                true=check(A),
                true=check(B),
                true=check(D),
                complete.
            use(Row,Expect) ->
                same=compare(Expect,Row#row.two),
                Row.
            revise(#row{one=A,three=B}=R,K) ->
                R#row{one=pair(A,K),three=pair(B,K)}.
            either(#row{one=A,three=B},K) -> flag(A,K) orelse flag(B,K).
            both(#row{one=A,three=B},K) -> flag(A,K) andalso flag(B,K).
            pair(X,Y) -> {X,Y}.
            flag(fail,X) -> erlang:error(X);
            flag(X,_) -> X.
            compare(X,X) -> same;
            compare(A,B) -> {A,B}.
            check(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "field_checks.erl"));
        if (!Body("clear").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("use").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("either").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("both").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("clear").Count(op => Opcode(op) == ExactEqualTest) != 4
            || !Body("repeated").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("both").Any(op => Opcode(op) == SelectValue)
            || !Body("either").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongCheckedFieldEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectionAcrossReductions = "Retain the aggregate across calls and require proof before dropping the nil test.";

    private static void VerifyProjectionAcrossReductions()
    {
        const string source = """
            -module(list_reductions).
            -export([reduce/1, pair/1, unchecked/1, pages/2, scan/3]).
            -record(columns,{x,y,z}).
            reduce(Rows) ->
                {Xs,Zs,Ys} = columns(Rows),
                #columns{x=first(Xs),z=first(Zs),y=first(Ys)}.
            columns(Rows) ->
                Xs = [X || {X,_,_} <- Rows],
                Zs = [Z || {_,_,Z} <- Rows],
                Ys = [Y || {_,Y,_} <- Rows],
                {Xs,Zs,Ys}.
            first([H|T]) -> loop(T,H).
            loop([],A) -> A;
            loop([H|T],A) ->
                N = combine(H,A),
                loop(T,N).
            unchecked([H|T]) -> other(T,H).
            other([],A) -> A;
            other([H|T],A) ->
                N = combine(H,A),
                other(T,N).
            combine(X,A) -> A-X.
            pair(#columns{x=A,z=C}) -> combine(twice(A),twice(C)).
            twice(A) -> A*2.

            pages(stop,S) -> S;
            pages({L,Cont},S) ->
                N = lists:foldl(fun(X,A) -> X+A end,S,L),
                pages(resume(Cont),N).
            resume(C) -> C.

            scan(done,S,A) ->
                case probe(S) of
                    done -> closed = finish(S), A;
                    K -> scan(K,S,A)
                end;
            scan(K,S,A) ->
                Next = advance(S,K),
                Item = read_key(S,K),
                written = write_key(A,Item),
                scan(Next,S,A).
            probe(reopen) -> again;
            probe(_) -> done.
            finish(bad_close) -> denied;
            finish(_) -> closed.
            advance(reopen,again) -> throw(retried);
            advance(early,_) -> throw(first);
            advance(_,_) -> done.
            read_key(early,_) -> exit(second);
            read_key(_,K) -> K.
            write_key(bad_write,_) -> missing;
            write_key(_,_) -> written.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "list_reductions.erl"));
        if (!Body("reduce").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("pair").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("scan").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("scan").Count(op => Opcode(op) == TrimFrame) != 2
            || Body("loop").Any(op => Opcode(op) == IsNil)
            || !Body("other").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongProjectionAcrossReductions);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedGeneratorKeys = "Keep generator continuation captures live and preserve exact key comparisons.";

    private static void VerifyNestedGeneratorKeys()
    {
        const string source = """
            -module(spine_probe).
            -export([make_slots/0, too_few_slots/0, flatten_rows/1, collect_rows/2]).
            attach_slot(X,Y) -> {Y,X}.
            make_slots() ->
                [A,B] = [attach_slot(X,red) || X <- [one,two]],
                [C,D] = [attach_slot(X,blue) || X <- [three,four]],
                {slots,D,A,B,C}.
            too_few_slots() ->
                [A,B] = [attach_slot(X,red) || X <- [one]],
                [C,D] = [attach_slot(X,blue) || X <- [three,four]],
                {slots,D,A,B,C}.
            read_rows({rows,R}) -> R.
            flatten_rows({container,Input,_}) ->
                #{K => V || {Cells,_} <- read_rows(Input), {K,V} <- Cells}.
            check_rows(exact,[{K,[{_,{_,K}}]}]) -> true;
            check_rows(Goal,Rows) -> Goal =:= Rows.
            collect_rows({container,Goal,_} = Original,Source) ->
                Input = read_rows(Source),
                Groups = [{Key,[Cell || {_,{_,K}} = Cell <- Input, K =:= Key]} ||
                          Key <- lists:usort([Key || {_,{_,Key}} <- Input])],
                true = check_rows(Goal,Groups),
                Original.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "spine_probe.erl"));
        if (!Body("make_slots").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("flatten_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("collect_rows").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("-collect_rows/2-lc$^1/1-0-").Any(op => Opcode(op) == IsNil)
            || !Body("-collect_rows/2-lc$^2/1-1-").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("-flatten_rows/1-lc$^1/1-1-").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongNestedGeneratorKeys);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCapturedFilterTail = "Consume the list tail once and keep numeric guards distinct from exact matches.";

    private static void VerifyCapturedFilterTail()
    {
        const string source = """
            -module(filter_flow).
            -export([matches/1,verify/1,source/0,consume/2,notify/4,probe/1,opaque/1]).
            matches(K) -> [X || X <- ?MODULE:source(), X == K] == [K].
            source() -> get(rows).
            verify(K) ->
                case matches(K) of
                    true -> {ok,one};
                    false ->
                        case ?MODULE:probe(K) of
                            none -> absent;
                            many -> put(result,K), {ok,repeated}
                        end
                end.
            opaque(K) ->
                case ?MODULE:probe(K) of
                    true -> found;
                    false -> missing
                end.
            probe(_) -> get(mode).
            consume(_,[]) -> ok;
            consume(S,[{X,Y,Z}|Rest]) ->
                ?MODULE:notify(S,X,Y,Z),
                consume(S,Rest).
            notify(S,X,Y,Z) -> put(S,[{X,Y,Z}|get(S)]).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "filter_flow.erl"));
        if (!Body("matches").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("consume").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("-matches/1-lc$^0/1-0-").Any(op => Opcode(op) == NumericEqualTest)
            || Body("verify").Count(op => Opcode(op) == SelectValue) != 1
            || !Body("opaque").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongCapturedFilterTail);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongThreadedCallArguments = "Keep the option fields and tail live through checked calls without retaining overwritten roots.";

    private static void VerifyThreadedCallArguments()
    {
        const string source = """
            -module(threaded_columns).
            -export([walk/3, run/4, describe/2, checked/1]).
            -record(bundle,{first,second,bits,items,limit,tail}).
            walk(X,Y,[{K,V}|R]) when is_list(K),is_list(V) ->
                pass = visit(X,Y,K,V,stage),
                walk(X,Y,R);
            walk(_X,_Y,[]) -> done.
            visit(_,_,[],_,stage) -> empty;
            visit(_,_,_,_,stage) -> pass.
            run(A,B,{U,V,L,T},R) ->
                P = #bundle{first=U,second=V,bits=bit,items=R,limit=L,tail=T},
                {simple(B,P),chain(A,B,P)}.
            simple(B,P) ->
                #bundle{items=I,bits=F} = P,
                Product = pair(B,F),
                pair({result,Product},[seen,{items,I}]).
            checked(P) ->
                #bundle{items=I,bits=F} = P,
                Product = pair(value,F),
                pair({result,Product},[seen,{items,I}]).
            chain(A,B,P) ->
                #bundle{first=U,second=V,bits=F,items=I,limit=L,tail=T} = P,
                Limit = case L of [] -> 3; N -> N end,
                Settings = case {U,V} of
                    {[],[]} -> [];
                    {_,[]} -> [{left,U}];
                    {_,_} -> [{left,U},{right,V}]
                end ++ [extra] ++ T,
                {ready,_} = initialize(start),
                {built,Outer} = combine(convert(A),Limit,Settings),
                {done,Inner} = wrap(Outer,label),
                walk(Outer,Inner,I),
                result(Outer,Inner,pair(B,F),stop).
            initialize(X) -> {ready,X}.
            convert(A) -> {converted,A}.
            combine(_,reject,_) -> rejected;
            combine(A,L,S) -> {built,{A,L,S}}.
            wrap({_,bad,_},_) -> failed;
            wrap(_,Label) -> {done,Label}.
            result(A,B,C,D) -> {A,B,C,D}.
            pair(A,B) -> {A,B}.
            describe(Item,Extra) ->
                Head = seed(),
                "p:" ++ atom_to_list(Head) ++ separator() ++ atom_to_list(Item) ++ ":" ++ Extra.
            seed() -> key.
            separator() -> "-".
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "threaded_columns.erl"));
        if (!Body("simple").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("checked").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("chain").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("walk").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("checked").Any(op => Opcode(op) == IsTaggedTuple)
            || Body("chain").Count(op => Opcode(op) == IsNil) != 4
            || !Body("walk").Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongThreadedCallArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedTimedArguments = "Remove each matched message before evaluating a dependent timeout.";

    private static void VerifyNestedTimedArguments()
    {
        const string source = """
            -module(timed_flow).
            -export([stage_route/4, stage_end/2]).
            -record(stage_settings,{extras=[],extend,start,first,next,clean=true}).
            settings(Extend,{Start,First,Next}) ->
                #stage_settings{extend=Extend,start=Start,first=First,next=Next}.
            stage_route(Left,Right,Extend,Timing) ->
                stage_inner(Left,Right,settings(Extend,Timing)).
            stage_end(Key,Delay) ->
                stage_finish(Key,settings(false,{Delay,0,0})).
            stage_key(_,Key) -> Key.
            stage_host() -> list_to_atom("near").
            stage_short(_,_) -> put(stage_branch,short).
            stage_long(_,_,_) -> put(stage_branch,long).
            stage_select() -> get(stage_selection).
            stage_open() -> ticket.
            stage_action(X,Y,Z,K) -> put(stage_action,{X,Y,Z,K}).
            stage_check(_,none) -> denied;
            stage_check(_,_) -> accepted.
            stage_probe(_,missing) -> {failure,missing,other};
            stage_probe(_,skip) -> {done,another};
            stage_probe(K,_) -> {done,K}.
            stage_emit(K,L) -> put(stage_args,{K,L}).
            stage_cancel(K) -> put(stage_cancel,K).
            stage_inner(Host,Arg,Opts) ->
                Key = stage_key(Host,Arg),
                Entries = lists:append([[{l,[Key,self()]}],Opts#stage_settings.extras,[{r,[Key,self()]}]]),
                All = if Opts#stage_settings.extend -> [{p,[node()]}|Entries]; true -> Entries end,
                Choice = stage_host(),
                _ = if Choice == Host -> stage_short(Arg,Opts); true -> stage_long(Host,Arg,Opts) end,
                Initial = Opts#stage_settings.start,
                Wait = Opts#stage_settings.first,
                More = Opts#stage_settings.next,
                Result = case stage_check(Key,Initial) of
                    accepted ->
                        case stage_select() of
                            true -> Token = stage_open(), stage_action(Token,first,act,[Key]);
                            false -> quiet
                        end,
                        stage_emit(Key,All),
                        receive
                            {begin_stage,Key} ->
                                receive {finish_stage,Key} -> {done,Key}
                                after More * 4 -> {failed,late,Key}
                                end
                        after Wait * 2 -> {failed,early,Key}
                        end;
                    denied -> {failed,absent,Key}
                end,
                _ = case Result of
                    {done,Key} -> quiet;
                    {failed,Why,Key} when Why == early orelse Why == late, Opts#stage_settings.clean ->
                        stage_cancel(Key);
                    _ -> quiet
                end,
                Result.
            stage_finish(Key,Opts) ->
                {Enabled,Token} = case stage_select() of
                    true ->
                        Id = stage_open(),
                        stage_action(Id,second,pre,[Key]),
                        {true,Id};
                    false -> {false,empty}
                end,
                stage_action(Key,second,effect,[]),
                Limit = Opts#stage_settings.start,
                case stage_probe(Key,Limit) of
                    {done,Key} ->
                        if Enabled -> stage_action(Token,second,post,[Key]); true -> quiet end,
                        {done,Key};
                    Error -> Error
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "timed_flow.erl"));
        if (!Body("stage_inner").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("stage_finish").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("stage_inner").Count(op => Opcode(op) == RemoveMessage) != 2
            || Body("stage_inner").Count(op => Opcode(op) == WaitTimeout) != 2
            || Body("stage_inner").TakeWhile(op => Opcode(op) != WaitTimeout).Count(op => Opcode(op) == RemoveMessage) != 2)
        {
            throw new InvalidOperationException(WrongNestedTimedArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFiniteCallAlternatives = "Use closed return facts for exhaustive arms and preserve checks on unknown keys and open alternatives.";

    private static void VerifyFiniteCallAlternatives()
    {
        const string source = """
            -module(finite_replies).
            -export([enter/2, enter/3, leave/3, name/2, option/1, numeric/1, dynamic_key/3, uncertain/3]).
            enter(_First = B, _Second = C) when is_list(C) ->
                enter(default(), B, C);
            enter(A, B) ->
                enter(A, B, []).
            default() -> auto.
            enter(A,B,C) ->
                K = make_key(A,B),
                case enabled() of
                    false -> {fail,offline,self()};
                    true ->
                        case classify(K) of
                            vacant -> V = read_value(C), store(A,B,V);
                            {taken,temporary} -> {fail,busy,K};
                            {taken,fixed} -> {fail,locked,K}
                        end
                end.
            enabled() -> true.
            make_key(A,B) -> {A,B}.
            classify({_,B}) ->
                case B of
                    short -> {taken,temporary};
                    full -> {taken,fixed};
                    _ -> vacant
                end.
            read_value(raise) -> throw(read);
            read_value(C) -> {ok,C}.
            store(A,B,V) -> {A,B,V}.
            leave(A,B,C) ->
                K = make_key(A,B),
                case classify(K) of
                    {taken,fixed} -> V = read_value(C), erase_key(K,V);
                    {taken,temporary} -> {fail,busy,K};
                    vacant -> {fail,missing,K}
                end.
            erase_key(K,V) -> {K,V}.

            uncertain(A,B,C) ->
                K = make_key(A,B),
                case unknown(K) of
                    {taken,fixed} -> V = read_value(C), erase_key(K,V);
                    {taken,temporary} -> {fail,busy,K};
                    vacant -> {fail,missing,K}
                end.
            unknown({unexpected,_}) -> {taken,other};
            unknown(X) -> classify(X).

            name(H,N) ->
                case lists:member($-,atom_to_list(N)) of
                    true -> N;
                    false -> list_to_atom(atom_to_list(N) ++ "-" ++ atom_to_list(H))
                end.
            option(L) -> lookup(color,L,missing).
            lookup(K,L,D) ->
                case lists:keyfind(K,1,L) of
                    false -> D;
                    {K,V} -> V
                end.
            numeric(L) -> lookup_num(1,L,missing).
            lookup_num(K,L,D) ->
                case lists:keyfind(K,1,L) of
                    false -> D;
                    {K,V} -> V
                end.
            dynamic_key(K,L,D) ->
                case lists:keyfind(K,1,L) of
                    false -> D;
                    {K,V} -> V
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "finite_replies.erl"));
        if (!Body("leave").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("dynamic_key").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || Body("leave").Any(op => Opcode(op) == CaseEnd)
            || !Body("uncertain").Any(op => Opcode(op) == CaseEnd)
            || Body("lookup_num").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("dynamic_key").Any(op => Opcode(op) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongFiniteCallAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTerminalFrameEdges = "Exclude nonreturning calls from a join and retain the nil check on unproven list inputs.";

    private static void VerifyTerminalFrameEdges()
    {
        const string source = """
            -module(entry_spans).
            -export([split/1,loose/2,run/4,choose/0,work/1]).
            split(A) ->
                L = atom_to_list(A),
                {prefix(45,L),suffix(45,L)}.
            prefix(_,[]) -> [];
            prefix(X,[X|_]) -> [];
            prefix(X,[Y|T]) -> [Y|prefix(X,T)].
            suffix(_,[]) -> [];
            suffix(X,[X|T]) -> T;
            suffix(X,[_|T]) -> suffix(X,T).
            loose(_,[]) -> [];
            loose(X,[X|T]) -> T;
            loose(X,[_|T]) -> loose(X,T).
            run(Initial,B,C,D) ->
                X = case ?MODULE:choose() of
                    a -> first(Initial);
                    b -> first(second(Initial));
                    c -> exit(denied)
                end,
                Value = list_to_atom(lists:concat([B,"-",X])),
                case ?MODULE:work(Value) of
                    go -> finish(X,B,Value,C,D);
                    stop -> {missing,{key,Value}}
                end.
            choose() -> get(choice).
            first(S) -> S.
            second(S) -> S++"x".
            work(_) -> get(status).
            finish(X,B,V,C,D) -> {X,B,V,C,D}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "entry_spans.erl"));
        if (!Body("run").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("prefix").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("run").Any(op => Opcode(op) == TailExternalCallWithFrame)
            || Body("prefix").Any(op => Opcode(op) == IsNil)
            || Body("suffix").Any(op => Opcode(op) == IsNil)
            || !Body("loose").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongTerminalFrameEdges);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetainedReplyArguments = "Keep the retained list and monitor arguments in their proven registers.";

    private static void VerifyRetainedReplyArguments()
    {
        const string source = """
            -module(reply_entry).
            -export([relay/1, exact/1, reordered/1, request/2, notify/3, retry/0, reject/0]).
            relay(Input) ->
                Text = atom_to_list(node()),
                Pair = combine(marker,Text),
                finish(Input,Pair,[],self()).
            combine(A,B) -> {A,B}.
            finish(A,B,C,P) -> {A,B,C,P}.

            exact([A,B,C]) ->
                true,
                package(first,last,[A,B,C]).
            reordered([A,B,C]) -> package(first,last,[B,A,C]).
            package(K,T,L) -> {K,T,L}.

            request(A,B) ->
                deliver(answer,value,[self(),A,B]),
                receive {answer,Result} -> Result end.
            deliver(_,_,[_,fail,_]) -> throw(no_reply);
            deliver(Tag,Key,[P,A,B]) when P =:= self() -> P ! {Tag,{Key,A,B}}.

            notify(To,plain,P) when is_pid(P) ->
                To ! {done,{local,node(P)}};
            notify(To,Q,P) when is_pid(Q), is_pid(P) ->
                prepare(check,ok),
                inspect(Q),
                inspect(P),
                To ! {sent,{via,node(P)}},
                combine(Q,P).
            prepare(X,Y) -> {X,Y}.
            inspect(P) -> is_pid(P).

            retry() -> attempt(0).
            reject() -> attempt(9).
            attempt(I) ->
                K = unwrap(package_key([index,I])),
                case catch submit(K,self()) of
                    accepted -> K;
                    {'EXIT',{busy,_}} -> attempt(I+1)
                end.
            package_key([index,N]) -> {entry,N}.
            unwrap({entry,N}) -> N.
            submit(0,_) -> erlang:error(busy);
            submit(1,_) -> accepted;
            submit(_,_) -> throw(unexpected).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "reply_entry.erl"));
        if (!Body("relay").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("notify").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("request").Any(op => Opcode(op) == AllocateHeap)
            || !Body("notify").Any(op => Opcode(op) == TrimFrame)
            || !Body("attempt").Any(op => Opcode(op) == AllocateHeap)
            || Body("exact").Count(op => Opcode(op) == IsNonemptyList) != 3)
        {
            throw new InvalidOperationException(WrongRetainedReplyArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetainedMailboxFields = "Preserve message removal and selective receive edges while compacting the active frame.";

    private static void VerifyRetainedMailboxFields()
    {
        const string source = """
            -module(mailbox_transfer).
            -export([report_to/1, forward/1, choose_peer/2, wait_id/1, announce/2, exchange/7]).
            note(A,B) -> {A,B}.
            reject(X) -> {rejected,X}.
            report_to({bad,X}) ->
                note(detail,[self(),X]),
                reject(X);
            report_to(empty) ->
                note(none,[self()]),
                reject(empty);
            report_to(P) when is_pid(P) -> forward(P).
            forward(P) ->
                receive X -> P ! X end,
                forward(P).
            choose_peer(P,Q) when is_pid(P), is_pid(Q) -> choose_loop(P,Q).
            choose_loop(P,Q) ->
                receive
                    {peer,P,_} ->
                        reject(Q),
                        Q ! {ready,node()};
                    {peer,Q,_} -> reject(P);
                    _ -> choose_loop(P,Q)
                end.
            wait_id(Id) ->
                receive
                    {ready,Id} -> complete();
                    _ -> wait_id(Id)
                end.
            complete() -> finished.
            announce(Destination,Address) ->
                note(enabled,true),
                note(Destination,true),
                {Address,Destination} ! {self(),ready},
                wait_id(Destination).
            seed(N) -> {token,N}.
            source_mode(missing) -> {err,empty};
            source_mode(Mode) -> {valid,Mode}.
            request(Host,Name,Args,Token,Mode) ->
                case source_mode(Mode) of
                    {valid,X} -> {valid,{Host,Name,Args,Token,X}};
                    Other -> Other
                end.
            acknowledge(P,Extra,Id) -> {received,P,Extra,Id}.
            exchange(P,Host,Name,Id,Args,Extra,Mode) ->
                Token = seed(2),
                case request(Host,Name,Args,Token,Mode) of
                    {valid,Data} ->
                        note({started,Data},[only]),
                        receive
                            {Ref,arrived} ->
                                reject(Token),
                                acknowledge(P,Extra,Ref)
                        after 1 ->
                            Id = list_to_atom(lists:concat([Name,"_",Host])),
                            case reject(Id) of
                                confirm -> note(Id,left), ok;
                                _ -> ok
                            end,
                            P ! {out,{err,expired}}
                        end;
                    Other -> P ! {out,Other}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mailbox_transfer.erl"));
        if (!Body("exchange").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 7)
            || !Body("choose_loop").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("announce").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("forward").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("exchange").Any(op => Opcode(op) == WaitTimeout)
            || !Body("exchange").Any(op => Opcode(op) == RemoveMessage)
            || !Body("choose_loop").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongRetainedMailboxFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedListLifetimes = "Keep singleton tails checked and release constructor inputs after their last use.";

    private static void VerifyNestedListLifetimes()
    {
        const string source = """
            -module(retained_lists).
            -export([take/1, flat/0, missing/0, choose/0, wrap/1, bundle/3]).
            take([]) -> [];
            take([stop|_]) -> [];
            take([H|T]) -> [H|take(T)].
            read_key(valid) -> {found,[[alpha]]};
            read_key(extra) -> {found,[[alpha,beta]]}.
            flat() ->
                case read_key(valid) of
                    {found,[[X]]} -> X;
                    _Else -> fallback
                end.
            missing() ->
                case read_key(extra) of
                    {found,[[X]]} -> X;
                    _ -> fallback
                end.
            choose() ->
                A = case read_key(valid) of {found,[[X]]} -> X; _ -> fallback end,
                case test_choice(A) of
                    absent -> {fail,absent};
                    B -> {success,B}
                end.
            test_choice(alpha) -> beta;
            test_choice(_) -> absent.
            probe("a") -> join;
            probe(_) -> keep.
            wrap([V]) -> "[" ++ V ++ "]";
            wrap([V,H|T]) ->
                case probe(V) of
                    join -> wrap([V ++ "-" ++ H|T]);
                    _ -> "[" ++ V ++ "]" ++
                         lists:flatten(lists:map(fun(X) -> [":",X] end, [H|T]))
                end.
            bundle(Key,A,B) ->
                First = mark(B),
                Result = pieces([First,self(),middle(),A,self(),Key]),
                case suffix($:,symbol(self())) of
                    Key -> {same,Result};
                    _ -> case choose() of
                        {success,Field} -> {different,keep([Field,Key,Result])};
                        Other -> Other
                    end
                end.
            symbol(P) when is_pid(P) -> "x:y".
            pieces([First,P,M,A,Q,K]) when is_pid(P), P =:= Q -> {First,M,A,K}.
            mark(B) -> {initial,B}.
            middle() -> center.
            keep(V) -> V.
            suffix(_,[]) -> [];
            suffix(C,[C|R]) -> R;
            suffix(C,[_|R]) -> suffix(C,R).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "retained_lists.erl"));
        if (!Body("choose").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("bundle").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("wrap").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("wrap").Count(op => Opcode(op) == TrimFrame) != 3
            || Body("missing").Count(op => Opcode(op) == IsNil) != 2
            || !Body("take").Any(op => Opcode(op) == IsNil))
        {
            throw new InvalidOperationException(WrongNestedListLifetimes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClampedRangeEffects = "Keep division failures ordered and delay the guarded action frame until its first consumer.";

    private static void VerifyClampedRangeEffects()
    {
        const string source = """
            -module(range_probe).
            -export([bounds/0,input/3,print/1,record/3,enabled/2,emit/4,dynamic/2]).
            bounds() ->
                Total = ?MODULE:input(a,b,4*7),
                Width = max(3*4, Total div 3),
                Count = if Width > 3*4 -> 3; Width =< 3*4 -> max(2, Total div Width) end,
                {Width,Count}.
            input(_,_,_) -> get(total).
            print(A) -> list({test,9},A).
            list({X,Y},A) -> record(id,format,[X,Y,A]).
            dynamic({X,Y},A) -> record(other,fmt,[X,Y,A]).
            record(Key,Fmt,Args) ->
                case get(Key) of
                    undefined ->
                        case ?MODULE:enabled(test,log) of
                            true -> erlang:apply(?MODULE,emit,[#{origin=>sample},event|[Fmt,Args]]);
                            false -> ok
                        end,
                        put(Key,true),
                        ok;
                    true -> ok
                end.
            enabled(_,_) -> get(flag).
            emit(_,_,F,A) -> put(seen,{F,A}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "range_probe.erl"));
        if (!Body("bounds").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("record").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("bounds").Count(op => Opcode(op) == GcBifTwo) != 2
            || !Body("bounds").Any(op => Opcode(op) == IsGreaterOrEqual)
            || Body("record").TakeWhile(op => Opcode(op) != Allocate).Count(op => Opcode(op) == SelectValue) != 1
            || Body("record").Count(op => Opcode(op) == CaseEnd) != 2
            || Body("list").Any(op => Opcode(op) == GetTupleElement)
            || !Body("dynamic").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongClampedRangeEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRelayedCleanupCalls = "Keep unknown entry fields checked and preserve exact comparison and cleanup order.";

    private static void VerifyRelayedCleanupCalls()
    {
        const string source = """
            -module(join_probe).
            -export([compare/0, change/1, repair/0, open/0, variable/1]).
            compare() -> compare_entry(fixed).
            compare_entry(K) ->
                case {lookup(size),current()} of
                    {X,X} -> equal(K);
                    {A,B} ->
                        observe(A,B),
                        change_entry(K,A,B),
                        finish()
                end.
            lookup(size) -> get({?MODULE,size}).
            current() -> {4,2}.
            equal(K) -> {same,K}.
            observe(throw,_) -> throw(observed);
            observe(_,_) -> ignored.

            change(Value) -> change_entry(fixed,ignored,Value).
            change_entry(K,_,V) ->
                record_event(start,"checking",[V]),
                _ = case probe() of
                    {retry,{pending,_}} ->
                        _ = repair_entry(K),
                        _ = probe();
                    _ -> ok
                end,
                case decide(K,V) of
                    pass -> record_event(done,"success",[]);
                    {problem,{small,_,_}} ->
                        record_event(done,"specific",[]),
                        disable();
                    {problem,Reason} ->
                        record_event(done,"other",[Reason]),
                        disable()
                end,
                _ = cleanup(fixed),
                complete.
            decide(fixed,{4,2}) -> pass;
            decide(fixed,V) -> V.
            record_event(start,_,[stop]) -> throw(early);
            record_event(done,"other",[R]) -> throw({reported,R});
            record_event(_,_,_) -> ignored.
            disable() -> throw(disabled).
            probe() -> get({?MODULE,probe}).

            repair() -> repair_entry(fixed).
            repair_entry(K) ->
                case probe() of
                    {changed,fixed,{good,G},{bad,B}} -> report(fixed,G,B);
                    _ -> ignored
                end,
                _ = cleanup(K),
                finish().
            report(fixed,G,B) -> throw({fields,G,B}).
            cleanup(fixed) -> ok;
            cleanup(other) -> throw(other).
            finish() -> ended.

            open() -> open_entry(fixed).
            open_entry(K) ->
                case probe() of
                    {failed,R} -> handle(R), ignore(), [];
                    _ -> _ = cleanup(K), finish()
                end.
            handle(stop) -> throw(stopped);
            handle(_) -> ok.
            ignore() -> ok.
            variable(K) ->
                case probe() of
                    {failed,R} -> handle(R), ignore(), [];
                    _ -> _ = cleanup(K), finish()
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "join_probe.erl"));
        if (!Body("repair_entry").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("open_entry").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("variable").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("compare_entry").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("change_entry").Any(op => Opcode(op) == IsTaggedTuple)
            || !Body("variable").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongRelayedCleanupCalls);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStreamProducerDispatch = "Use the retained key only after proving it and preserve provider failure handling.";

    private static void VerifyStreamProducerDispatch()
    {
        const string source = """
            -module(stream_probe).
            -export([classify/1, route/2, verify/1, collect/0, collect_from/1, lookup/0, check_key/1, malformed/0]).
            classify(X) ->
                case lists:member(X,known_values()) of
                    false -> route(X,mode());
                    true -> ignored
                end.
            known_values() -> [seen].
            mode() -> active.
            route(X,active) ->
                case operation(first,X) of
                    done -> done;
                    {bad,again} -> _ = reset(), operation(second,X);
                    {bad,_Reason} -> stopped
                end;
            route(_X,skip) -> skipped;
            route(X,Handler) ->
                try Handler:verify(X) of
                    done -> done;
                    Other -> rejected(Handler,Other), rejected
                catch C:R:ST ->
                    failed(Handler,C,R,ST), reset(), caught
                end.
            operation(first,retry) -> {bad,again};
            operation(first,stop) -> {bad,other};
            operation(first,broken) -> {other,1};
            operation(first,unexpected) -> unexpected;
            operation(first,_) -> done;
            operation(second,X) -> {second,X}.
            verify(invalid) -> invalid;
            verify(raise) -> erlang:error(oops);
            verify(_) -> done.
            rejected(_,_) -> rejected.
            failed(_,error,oops,[_|_]) -> reported.
            reset() -> ready.
            collect() -> collect(token).
            collect_from(N) -> collect(token,N).
            collect(K) ->
                case chunk(K,start) of
                    {bad,closed} -> reset(), [];
                    {bad,R} -> note(K,R), [];
                    end_of_data -> [];
                    {More,Items} -> lists:reverse(clean(Items) ++ collect(K,More))
                end.
            collect(K,N) ->
                case chunk(K,N) of
                    {bad,closed} -> reset(), [];
                    {bad,R} -> note(K,R), [];
                    end_of_data -> [];
                    {More,Items} -> clean(Items) ++ collect(K,More)
                end.
            chunk(token,start) -> {more,[a,b]};
            chunk(token,more) -> {stop,[c]};
            chunk(token,stop) -> end_of_data;
            chunk(token,invalid) -> {unexpected,a,b};
            chunk(token,other) -> unexpected;
            chunk(token,broken) -> {bad,broken};
            chunk(token,closed) -> {bad,closed}.
            note(token,broken) -> noted.
            clean([_|_]=L) -> L.
            lookup() -> read_item(needle).
            read_item(Tag) ->
                {Tag,V} = lists:keyfind(needle,1,rows(valid)),
                V.
            check_key(Tag) ->
                {Tag,V} = lists:keyfind(needle,1,rows(valid)),
                V.
            malformed() -> read_invalid(needle).
            read_invalid(Tag) ->
                {Tag,V} = lists:keyfind(needle,1,rows(invalid)),
                V.
            rows(valid) -> [{needle,value}];
            rows(invalid) -> [{needle,value,extra}].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "stream_probe.erl"));
        if (!Body("read_item").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("check_key").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("check_key").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("read_item").Any(op => Opcode(op) == BadMatch)
            || !Body("route").Any(op => Opcode(op) == BuildStacktrace)
            || !Body("route").Any(op => Opcode(op) == DynamicApply))
        {
            throw new InvalidOperationException(WrongStreamProducerDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecoverableProducerDispatch = "Finish the inner try before handling the provider result and preserve exception class and stack.";

    private static void VerifyRecoverableProducerDispatch()
    {
        const string source = """
            -module(provider_probe).
            -export([choose_value/0, collect_values/0, status_value/0, dispatch_value/0, fetch_value/0]).
            probe_field(K) -> get(K).
            default_field(A,B) -> {A,B}.
            store_field(K,V) -> put(K,V).
            choose_value() ->
                case probe_field(option_slot) of
                    missing -> default_field(default,entry);
                    {set,X} -> X
                end.
            collect_values() ->
                case probe_field(option_slot) of
                    missing -> store_field(option_slot,[]), [];
                    {set,List} when is_list(List) -> [Entry ++ [mark] || Entry <- List];
                    {set,_} -> []
                end.
            blocked_flag() ->
                case get(blocked_slot) of true -> true; _ -> false end.
            running_flag() ->
                put(running_read,true),
                case get(running_slot) of false -> false; _ -> true end.
            status_value() ->
                Skip = blocked_flag() orelse not running_flag(),
                case probe_field(status_slot) of
                    {set,Key} when not Skip, is_atom(Key) -> Key;
                    missing when not Skip -> off;
                    _ -> off
                end.
            fetch_value() ->
                case get(data_slot) of
                    fail -> error(probe_failure);
                    finish -> exit(stopped);
                    Other -> Other
                end.
            probe_setup() -> ok.
            probe_notify(Key,A,B) -> put(probe_report,{Key,A,B}).
            probe_next(Key) -> {next,Key}.
            probe_reset(Key) -> {reset,Key}.
            probe_version(Key,V) -> {Key,V}.
            probe_retry() -> retried.
            probe_reopen(_) ->
                case get(reopen_slot) of
                    finish -> exit(stopped);
                    fail -> throw(again);
                    _ -> retry_ok
                end.
            probe_failure(X) -> put(probe_report,{failure,X}).
            probe_missing(P,V) -> put(probe_report,{missing,P,V}).
            probe_crash(P,C,R,S) -> put(probe_report,{crash,P,C,R,is_list(S)}).
            probe_end() -> put(probe_done,true).
            dispatch_value() ->
                probe_setup(),
                case status_value() of
                    on ->
                        try fetch_value() of
                            {accept,id} -> probe_next(id);
                            {changed,id,{first,A},{second,B}} ->
                                probe_notify(id,A,B),
                                probe_next(changed);
                            {issue,{reset,_}} -> probe_reset(id);
                            {issue,{invalid,new,format}} -> probe_reset(id);
                            {issue,{again,_}} ->
                                probe_setup(),
                                probe_next(again);
                            {issue,{upgrade,{version,V}}} ->
                                probe_version(id,V),
                                probe_retry();
                            {issue,{retry,yes}} ->
                                try probe_reopen(id) catch exit:_ -> [] end;
                            {issue,Reason} ->
                                probe_failure(Reason),
                                probe_end(),
                                []
                        catch exit:_ -> []
                        end;
                    off -> [];
                    Provider ->
                        try Provider:fetch_value() of
                            L when is_list(L) -> L;
                            Bad -> probe_missing(Provider,Bad), probe_end(), []
                        catch C:R:S -> probe_crash(Provider,C,R,S), probe_end(), []
                        end
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "provider_probe.erl"));
        if (!Body("status_value").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("dispatch_value").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("dispatch_value").Count(op => Opcode(op) == TryEnd) != 3
            || Body("dispatch_value").Count(op => Opcode(op) == TryCase) != 3
            || Body("dispatch_value").Count(op => Opcode(op) == TrimFrame) != 2
            || !Body("collect_values").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongRecoverableProducerDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedPairEffects = "Keep nested list length and exact equality checks before accepting a pair. Reuse the original argument list and trim after its last read.";

    private static void VerifyProjectedPairEffects()
    {
        const string source = """
            -module(project_probe).
            -export([choose/1, collect/2, update/2, build/3, attach/4]).
            -record(state,{target,items}).
            choose([{Btn,Op}|T]) ->
                case read(Btn) of
                    true -> Op;
                    false -> choose(T)
                end.

            collect([{Entry,Kind}|Rest],Acc) ->
                Text = read(Entry),
                case parse(Text) of
                    {valid,[{Kind,_Index,V}],_End} -> collect(Rest,[V|Acc]);
                    _Failure -> invalid
                end;
            collect([],Acc) -> lists:reverse(Acc).
            read(X) -> X.
            parse(V) -> V.

            update(State,Pairs) ->
                Names = lists:map(fun([K,V]) -> finish(pair(item,[K,V])) end,Pairs),
                confirm(State#state.target, Names),
                State#state{items=Pairs}.
            pair(item,[K,V]) -> {K,V}.
            finish(X) -> {done,X}.
            confirm(valid,[{done,{a,b}}]) -> ok;
            confirm(_,_) -> throw(unexpected).

            build(A,B,D) ->
                C = leaf(A,-2),
                R = attach(A,B,C,D),
                {R,C}.
            leaf(A,-2) -> {child,A}.
            attach(A,B,C,D) ->
                Root = root(8),
                Text = text(A,-3,B),
                Border = {margin,4},
                Mask = 1 bor 2 bor 4,
                _ = add(Root,Text,[{mask,Mask},Border]),
                _ = add(Root,C,[{mask,Mask bor 16},Border]),
                apply_value(C,convert(D)),
                Root.
            root(N) -> {root,N}.
            text(bad,_,_) -> throw(first);
            text(A,-3,B) -> {text,A,B}.
            add({root,8},{text,_,_},[{mask,7},{margin,4}]) -> ok;
            add({root,8},{child,_},[{mask,23},{margin,4}]) -> ok;
            add(_,_,_) -> throw(second).
            convert(bad) -> throw(third);
            convert(X) -> {converted,X}.
            apply_value({child,_},{converted,v}) -> ok;
            apply_value(_,_) -> throw(last).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "project_probe.erl"));
        if (!Body("choose").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("collect").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("attach").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("-update/2-fun-0-").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("collect").Any(op => Opcode(op) == ExactEqualTest)
            || Body("attach").Count(op => Opcode(op) == TrimFrame) != 3
            || !Body("update").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongProjectedPairEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongIntersectingColumns = "Keep the independent selector routes and the failure edge of a captured list generator.";

    private static void VerifyIntersectingColumns()
    {
        const string source = """
            -module(route_probe).
            -export([route_sample/2]).
            inspect_sample(X) -> X.
            mark_on(X) -> put(sample,{on,X}).
            mark_off(X) -> put(sample,{off,X}).
            finish_sample(X) -> put(sample,{closed,X}).
            convert_sample(invalid) -> throw(not_convertible);
            convert_sample(X) -> {converted,X}.
            validate_sample(missing) -> absent;
            validate_sample(_) -> [pass].
            route_sample({packet,_,stop},{box,_,_,_,_,_,Ctl,_,_}) ->
                finish_sample(Ctl), stopped;
            route_sample({packet,{signal,edit},_},{box,Text,_,special,_,Button,_,_,_}) ->
                Value = inspect_sample(Text),
                mark_off(Button),
                {changed,convert_sample(Value)};
            route_sample({packet,{signal,edit},_},{box,Text,_,_,_,Button,_,Check,_}) ->
                Value = inspect_sample(Text),
                case validate_sample(Check) of
                    absent -> mark_off(Button);
                    _Other when Value =/= [] -> mark_on(Button);
                    _ -> mark_off(Button)
                end,
                ignored;
            route_sample({packet,{signal,select_item},_},{box,_,_,special,Sel,Button,_,_,_}) ->
                case inspect_sample(Sel) of
                    {Count,_} when Count > 2 -> mark_on(Button);
                    _ -> mark_off(Button)
                end,
                ignored;
            route_sample({packet,{signal,Kind},Id},{box,Text,Items,special,Sel,_,Ctl,_,_})
                when Id =:= commit; Kind =:= chosen ->
                Token = inspect_sample(Text),
                {_,Indices} = inspect_sample(Sel),
                Matches = [[convert_sample(Token)|lists:nth(Index+2,Items)] || Index <- Indices],
                finish_sample(Ctl),
                {picked,Matches,active};
            route_sample({packet,_,commit},{box,Text,_,_,_,_,Ctl,Check,Mode}) ->
                Token = inspect_sample(Text),
                Status = validate_sample(Check),
                Setting = inspect_sample(Mode),
                finish_sample(Ctl),
                {picked,[[convert_sample(Token)|Status]],Setting};
            route_sample(_,_) -> ignored.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "route_probe.erl"));
        if (!Body("route_sample").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("-route_sample/2-lc$^0/1-0-").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("route_sample").Count(op => Opcode(op) == Allocate) != 6
            || !Body("route_sample").Any(op => Opcode(op) == SelectValue)
            || !Body("-route_sample/2-lc$^0/1-0-").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongIntersectingColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCapturedPairEffects = "A remote producer still requires a pair guard. A proven pair releases its temporary before the effect.";

    private static void VerifyCapturedPairEffects()
    {
        const string source = """
            -module(capture_fields).
            -export([pair/3,run/3,send/3,checked/3]).
            run(Receiver,Window,Input) ->
                F = fun({Item,Name,Size}) ->
                        {Box,Entry}=pair(Window,Name,Size),
                        _ = ?MODULE:send(Receiver,Box,[shared]),
                        {Entry,Item}
                    end,
                F(Input).
            pair(Window,Name,Size) -> {{Window,Name},Size}.
            send(fail,_,_) -> throw(rejected);
            send(K,B,Options) -> put(K,{B,Options}).
            checked(Receiver,Window,Input) ->
                F = fun({Item,Name,Size}) ->
                        {Box,Entry}=?MODULE:pair(Window,Name,Size),
                        _ = ?MODULE:send(Receiver,Box,[shared]),
                        {Entry,Item}
                    end,
                F(Input).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "capture_fields.erl"));
        if (!Body("-run/3-fun-0-").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("-run/3-fun-0-").Count(op => Opcode(op) == IsTuple) != 1
            || Body("-checked/3-fun-0-").Count(op => Opcode(op) == IsTuple) != 2
            || !Body("-run/3-fun-0-").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongCapturedPairEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSelectedLinearRows = "Reserve the common frame before the selector and check an unproven result before projecting it.";

    private static void VerifySelectedLinearRows()
    {
        const string source = """
            -module(stage_probe).
            -export([assemble/5, require/1]).
            assemble(P,Q,fixed,M,_N) ->
                A = choose(P,0,fixed,[{slot,Q},{bits,1 bor 2}]),
                B = keep(4),
                L = item(A,1,label),
                U = keep(8),
                V = keep(U),
                T = item(A,-1,[{v,double(M)},{k,V}]),
                Options = [{bits,2 bor 4}],
                _ = use(B,L,Options),
                _ = use(B,T,[{extra,1},{bits,6}]),
                C = item(A,1,marker),
                D = item(A,2,entry),
                _ = use(B,C,Options),
                _ = use(B,D,Options),
                Id = keep(A),
                Last = wrap_owner(Id,[{parent,A}]),
                keep(Last),
                keep(A),
                {fixed,A,D,T,Last};
            assemble(P,Q,Kind,M,N) ->
                Name = case Kind of short -> left; long -> right end,
                Bits = 1 bor 2,
                A = choose(P,0,Name,[{slot,Q},{bits,Bits}]),
                B = keep(4),
                U = keep(8),
                V = keep(U),
                T = item(A,-1,[{k,V}]),
                C = choose(A,note,T,M),
                _ = use(B,C,[]),
                F = fun({K,X}) -> {K,X,A,B} end,
                Inputs = case Kind of short -> [{n,N}]; long -> [{n,N},{x,0}] end,
                Rows = lists:map(F,Inputs),
                {S,Detail} = pair(A),
                _ = use(B,S,[]),
                keep(B), keep(T),
                keep(A),
                Id = keep(A),
                Last = keep(Id),
                keep(Last),
                keep(A),
                {Kind,A,Rows,Detail,T,Last}.
            keep(X) -> X.
            double(X) -> X*2.
            choose(_,_,V,_) -> V.
            item(_,_,V) -> V.
            use(_,_,_) -> ok.
            wrap_owner(_, [{parent,V}]) -> {linked,V}.
            pair(A) -> {A,{pair,A}}.
            require(Input) -> {_,V}=keep(Input), V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "stage_probe.erl"));
        if (!Body("assemble").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 6)
            || !Body("assemble").Any(op => Opcode(op) == SelectValue)
            || !Body("assemble").Any(op => Opcode(op) == TrimFrame)
            || !Body("require").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongSelectedLinearRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDeferredNestedUpdates = "Only checked call edges justify removing the outer and inner guards. Preserve the map check and keep callbacks protected.";

    private static void VerifyDeferredNestedUpdates()
    {
        const string source = """
            -module(record_probe).
            -export([run/5, send/2, unchecked/1]).
            -record(frame,{id,inner}).
            -record(box,{peer,opts,seen=false,ready=false}).
            -record(packet,{text,lang}).

            run(Event,Inner,User,Method,S) ->
                _ = S#frame.inner,
                D = stage(Event,Inner,User,Method,S),
                {D,interval(D),idle(D)}.

            stage(Event,Inner,User,Method,S) ->
                D = #frame{inner=Child} = submit(Event,S#frame{inner=Inner}),
                observe(mark,D),
                callback(User,Method,D),
                D#frame{id=User,inner=Child#box{ready=true}}.
            submit(reject,_) -> other;
            submit(interrupt,D) -> D#frame{id=stop,inner=wrong};
            submit(_,D) -> D.
            observe(mark,#frame{id=stop}) -> throw(early);
            observe(_,_) -> ok.

            callback(A,B,#frame{inner=#box{peer={_,Peer}}}=D) ->
                catch (query(scope,hook,(D#frame.inner)#box.opts,context,7))(A,Peer,B).

            interval(#frame{inner=#box{opts=Options}}) ->
                {_Count,I} = begin
                    #{count:=X,tick:=Y} = query(scope,active,Options,context,8),
                    {X,Y}
                end,
                {{clock,tick},I,none}.
            idle(#frame{inner=#box{opts=Options}}) ->
                {{clock,idle},query(scope,idle,Options,context,9),none}.
            unchecked(#frame{inner=#box{opts=Options}}) ->
                {{clock,idle},query(scope,idle,Options,context,9),none}.

            query(scope,active,V,context,_) -> V;
            query(scope,idle,_,context,_) -> 42;
            query(scope,hook,_,context,_) -> fun hook/3;
            query(scope,format,_,context,_) -> fun echo/1.
            hook(_,_,_) -> throw(ignored).
            echo(V) -> V.

            send(Outer=#frame{inner=#box{seen=false}=Child},Value) ->
                F = query(scope,format,Child#box.opts,context,10),
                case F(Value) of
                    Text when is_binary(Text), byte_size(Text)>0 ->
                        Msg = #packet{text=Text,lang= <<>>},
                        D = Outer#frame{inner=Child#box{seen=true}},
                        deliver(Msg,D);
                    _ -> Outer
                end;
            send(D,_) -> D.
            deliver(Msg,D) -> {Msg,D}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_probe.erl"));
        if (!Body("interval").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 0)
            || !Body("callback").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || !Body("send").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || !Body("stage").Any(op => Opcode(op) == TrimFrame)
            || Body("idle").Any(op => Opcode(op) == IsTaggedTuple)
            || Body("unchecked").Count(op => Opcode(op) == IsTaggedTuple) != 2
            || !Body("interval").Any(op => Opcode(op) == IsMap))
        {
            throw new InvalidOperationException(WrongDeferredNestedUpdates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProductDispatch = "Select tuple widths before allocating, retain a fallback and isolate guarded record actions.";

    private static void VerifyProductDispatch()
    {
        const string source = """
            -module(product_probe).
            -export([qp_route/4]).
            -record(qp_msg,{who,name,kind}).
            -record(qp_info,{label,value,available}).
            -record(qp_env,{info}).
            qp_prepare(B,_) -> B.
            qp_pick(_,V,_) -> V.
            qp_set(X,Y,U,K,B) -> {X,Y,U,K,B}.
            qp_first({X,_,_,_,_}) -> {first,X}.
            qp_second({_,Y,_,_,_}) -> {second,Y}.
            qp_pair(X,Y) -> {X,Y}.
            qp_note(_,throw_note,_) -> throw(qp_note_failed);
            qp_note(_,_,_) -> ok.
            qp_error(_,X,_,_,_,B) -> {X,B}.
            qp_answer(_,Y) -> Y.
            qp_route(run, M = #qp_msg{who=U,name=N,kind=K}, State = {base,one}, B) ->
                E = qp_prepare(B,U),
                #qp_env{info=I} = E,
                case {N,I#qp_info.label,K} of
                    {"xy","z",fast} ->
                        case qp_pick(M,I#qp_info.value,I) of
                            {drop,_,{A,V}} ->
                                R = qp_pair(A,E#qp_env{info=V}),
                                {keep,R};
                            {add,U,{A,V}} ->
                                R = qp_set(A,V,U,K,E),
                                {done,R,[qp_first(R),qp_second(R),fixed]}
                        end;
                    {"xy","z",K} ->
                        case lists:member(K,I#qp_info.available) of
                            true ->
                                case qp_pick(M,I#qp_info.value,I) of
                                    {add,U,{A,V}} ->
                                        R = qp_set(A,V,U,K,E),
                                        {done,R,[qp_first(R),qp_second(R),fixed]};
                                    {drop,{U,Why},{A,V}} when K == 1 ->
                                        qp_note(U,Why,E),
                                        R = qp_pair(A,E#qp_env{info=V}),
                                        {changed,later,R};
                                    {drop,{U,Why},{A,V}} ->
                                        qp_note(U,Why,E),
                                        R = qp_pair(A,E#qp_env{info=V}),
                                        {keep,R}
                                end;
                            false ->
                                {again,[{run,M#qp_msg{kind=fast}}]}
                        end;
                    {N,_,_} when N =/= "xy" ->
                        {Msg,R} = qp_error(5,qp_pair(why,[N]),code,2,State,E),
                        {stop,Msg,R}
                end;
            qp_route(run,{envelope,_} = M,{a,one},E) ->
                case qp_answer(M,E#qp_env.info) of
                    {add,U,{A,V}} ->
                        R = qp_set(A,V,U,slow,E),
                        {done,R,[qp_first(R),qp_second(R),fixed]};
                    {drop,{U,Why},{A,V}} ->
                        qp_note(U,Why,E),
                        R = qp_pair(A,E#qp_env{info=V}),
                        {keep,R};
                    {memo,_,{A,V}} ->
                        R = qp_pair(A,E#qp_env{info=V}),
                        {saved,R}
                end;
            qp_route(run,{envelope,_} = M,{b,one},E) ->
                {add,U,{A,V}} = qp_answer({wrapped,M},E#qp_env.info),
                R = qp_set(A,V,U,slow,E),
                {done,R,[qp_first(R),qp_second(R),fixed]};
            qp_route(T,M,S,E) -> qp_fallback(T,M,S,E).
            qp_fallback(T,M,S,E) -> {fallback,T,M,S,E}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "product_probe.erl"));
        if (!Body("qp_route").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || !Body("qp_route").TakeWhile(op => Opcode(op) != Allocate).Any(op => Opcode(op) == IsTuple)
            || Body("qp_route").Count(op => Opcode(op) == SelectValue) < 3
            || Body("qp_route").Count(op => Opcode(op) == CaseEnd) < 2)
        {
            throw new InvalidOperationException(WrongProductDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedAritySelection = "Keep one callback frame and release the probe handler before entering either catch.";

    private static void VerifyProtectedAritySelection()
    {
        const string source = """
            -module(select_probe).
            -export([run/3,lookup/5]).
            -record(values,{setting,extra}).
            -record(box,{items}).
            run(A,B,#box{}=R) -> invoke(A,B,R).
            invoke(_,none,_) -> unused;
            invoke(A,B,#box{items=#values{extra={Item,_},setting=Setting}}) ->
                {Key,Payload}=case B of
                    {failed,Reason} -> {notify,Reason};
                    _ -> {check,B}
                end,
                F=?MODULE:lookup(fast,Key,Setting,alt,1),
                try erlang:fun_info(F,arity) of
                    {arity,2} -> catch F(A,Payload);
                    {arity,3} -> catch F(A,Item,Payload);
                    _ -> skipped
                catch
                    _:_ -> rejected
                end.
            lookup(_,Key,F,_,_) -> put(key,Key), F.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "select_probe.erl"));
        if (!Body("invoke").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || Body("invoke").TakeWhile(op => Opcode(op) != Allocate).Count(op => Opcode(op) == IsTaggedTuple) != 1
            || Body("invoke").Count(op => Opcode(op) == CatchEnter) != 2
            || !Body("invoke").TakeWhile(op => Opcode(op) != CatchEnter).Any(op => Opcode(op) == TryEnd)
            || !Body("invoke").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongProtectedAritySelection);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtRecordAccess = "An access under catch cannot prove a record for the following call.";

    private static void VerifyCaughtRecordAccess()
    {
        const string source = """
            -module(unproven_probe).
            -export([run/3,lookup/5]).
            -record(values,{setting,extra}).
            -record(box,{items}).
            run(A,B,R) ->
                _ = catch R#box.items,
                invoke(A,B,R).
            invoke(_,none,_) -> unused;
            invoke(A,B,#box{items=#values{extra={Item,_},setting=Setting}}) ->
                {Key,Payload}=case B of
                    {failed,Reason} -> {notify,Reason};
                    _ -> {check,B}
                end,
                F=?MODULE:lookup(fast,Key,Setting,alt,1),
                try erlang:fun_info(F,arity) of
                    {arity,2} -> catch F(A,Payload);
                    {arity,3} -> catch F(A,Item,Payload);
                    _ -> skipped
                catch
                    _:_ -> rejected
                end.
            lookup(_,Key,F,_,_) -> put(key,Key), F.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "unproven_probe.erl"));
        if (!Body("invoke").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 5)
            || Body("invoke").TakeWhile(op => Opcode(op) != Allocate).Count(op => Opcode(op) == IsTaggedTuple) != 2)
        {
            throw new InvalidOperationException(WrongCaughtRecordAccess);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordGuardForwarding = "Keep entry registers intact on guard failure and allocate only after the record tail path.";

    private static void VerifyRecordGuardForwarding()
    {
        const string source = """
            -module(guard_probe).
            -export([expand/2,forward/2,unwrap/1,observe/4,finish/2,accept/3]).
            -record(data,{slot,flag}).
            expand(R,K) when is_record(R,data), is_atom(K) -> ?MODULE:accept(prefix,R,K).
            forward(P,R) when is_pid(P), is_record(R,data) -> ?MODULE:finish(P,R).
            unwrap(R) when is_record(R,data) -> unwrap(R#data.slot);
            unwrap(X) ->
                ?MODULE:observe(9,test,origin,[{line,p}, {key,X}]),
                ?MODULE:finish(X,[ok]).
            observe(9,test,origin,[{line,p},{key,X}]) -> put(seen,X).
            finish(A,B) -> {A,B}.
            accept(T,R,K) -> {T,R,K}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guard_probe.erl"));
        if (Array.FindIndex(Body("forward"), op => Opcode(op) == IsTaggedTuple) >= Array.FindIndex(Body("forward"), op => Opcode(op) == IsPid)
            || !Body("expand").TakeWhile(op => Opcode(op) != Move).Any(op => Opcode(op) == IsAtom)
            || !Body("unwrap").TakeWhile(op => Opcode(op) != AllocateHeap).Any(op => Opcode(op) == TailLocalCall)
            || Body("unwrap").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongRecordGuardForwarding);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtProductLookup = "Merge identical wildcard exits, keep distinct list results and omit a line before the retired local tail.";

    private static void VerifyCaughtProductLookup()
    {
        const string source = """
            -module(effects_probe).
            -export([make/3, submit/2, ensure/1, contrast/1]).
            -record(unit,{owner,id,mode}).
            make(A,{_,_}=I,M) -> build(A,I,M);
            make(A,I0,M) ->
                {found,I} = resolve(I0,default),
                build(A,I,M).
            resolve(invalid,_) -> missing;
            resolve(Key,Default) -> {found,{Key,Default}}.
            build(A,I,M) ->
                U = #unit{owner=A,id=I,mode=M},
                ensure(U),
                U.
            ensure(U) ->
                Defaults=[x,y,z],
                K={U,x},
                case (catch read_row(table,K)) of
                    [] -> init_row(U,Defaults);
                    [_] -> exists;
                    _ -> exists
                end.
            contrast(U) ->
                Defaults=[x,y,z],
                K={U,x},
                case (catch read_row(table,K)) of
                    [] -> init_row(U,Defaults);
                    [_] -> exists;
                    _ -> other
                end.
            read_row(table,{absent,x}) -> [];
            read_row(table,{crash,x}) -> erlang:error(badrow);
            read_row(table,{many,x}) -> [a,b];
            read_row(table,{improper,x}) -> [a|b];
            read_row(table,{throw_nil,x}) -> throw([]);
            read_row(table,{_,x}) -> [a].
            init_row(U,Values) -> {initialized,U,Values}.
            submit(U,Data) when is_record(U, unit) ->
                #unit{owner=A,id=I,mode=M} = U,
                Result = consume(A,I,M,Data),
                _ = case Result of
                    accepted -> observe(U), measure(U,byte_size(Data));
                    _ -> nothing
                end,
                Result;
            submit(U,_Data) -> {failure,{invalid,U}}.
            consume(_,_,reject,_) -> denied;
            consume(_,_,_,_) -> accepted.
            observe(#unit{owner=stop}) -> erlang:error(stopped);
            observe(_) -> seen.
            measure(_,2) -> measured;
            measure(_,N) -> erlang:error({unexpected,N}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "effects_probe.erl"));
        if (!Body("make").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 2)
            || !Body("submit").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 3)
            || Body("ensure").Count(op => Opcode(op) == IsNil) != 1
            || Body("contrast").Count(op => Opcode(op) == IsNil) != 2
            || !Body("ensure").Zip(Body("ensure").Skip(1)).Any(pair => Opcode(pair.First) != Line && Opcode(pair.Second) == TailLocalCallWithFrame)
            || !Body("build").Any(op => Opcode(op) == AllocateHeap))
        {
            throw new InvalidOperationException(WrongCaughtProductLookup);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSharedMembershipResults = "Preserve short circuit evaluation and retain only live map cursor values across the membership tests.";

    private static void VerifySharedMembershipResults()
    {
        const string source = """
            -module(membership_probe).
            -export([qm_keys/1, qm_mode/1]).
            qm_keys(Opts) ->
                case lists:keymember(one,1,Opts) orelse lists:keymember(two,1,Opts) of
                    true -> Opts;
                    false -> qm_mode(Opts)
                end.
            qm_mode(Opts) ->
                case lists:member(alpha,Opts) of
                    true -> qm_choose(alpha,Opts);
                    false ->
                        case lists:member(beta,Opts) of
                            true -> qm_choose(beta,Opts);
                            false -> qm_choose(alpha,Opts)
                        end
                end.
            qm_choose(Mode,[_,Rows|_]) -> qm_scan(Mode,Rows,[done]).
            qm_scan(_Kind,[] = _End,Acc) -> Acc;
            qm_scan(alpha,[#{entry := #{kind := alpha,item := {F,S,_}}}|Rest],Acc)
                when (F =:= 4) orelse ((F =:= 5) andalso (S =:= 3)) ->
                qm_scan(alpha,Rest,Acc);
            qm_scan(alpha,[#{entry := #{kind := alpha,item := Item},opts := Opts}|Rest],Acc) ->
                case lists:member(good,Opts) of
                    true -> [{found,Item}|Acc];
                    false -> qm_scan(alpha,Rest,Acc)
                end;
            qm_scan(beta,[#{entry := #{kind := beta,item := {F,_}}}|Rest],Acc)
                when (F =:= 8) orelse (F =:= 10) ->
                qm_scan(beta,Rest,Acc);
            qm_scan(beta,[#{entry := #{kind := beta,item := Item},opts := Opts}|Rest],Acc) ->
                case lists:member(good,Opts) andalso not lists:member(bad,Opts) of
                    true -> [{got,Item}|Acc];
                    false -> qm_scan(beta,Rest,Acc)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "membership_probe.erl"));
        if (!Body("qm_scan").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 4)
            || Body("qm_keys").Any(op => Opcode(op) == SelectValue)
            || Body("qm_scan").Count(op => Opcode(op) == IsMap) != 4
            || Body("qm_scan").Count(op => Opcode(op) == SelectValue) != 2)
        {
            throw new InvalidOperationException(WrongSharedMembershipResults);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFreshRecordCall = "Materialize the unaliased record before entering a destructive fold. Preserve the guarded lookup and the try join.";

    private const string WrongDelayedRecordArguments = "Keep the nonadjacent temporary copy through swap selection and sort stack loads only afterwards.";

    private const string WrongCombinedFailureOrder = "Sort the implicit callback failure together with earlier and later closure failures.";

    private const string WrongGuardFacts = "Use direct boolean tests, protect length with one handler, and specialize only callbacks with proven arity.";

    private static void VerifyGuardedTypeFacts()
    {
        const string source = """
            -module(type_proof_probe).
            -export([valid/1, proper/2, only/1, route/2, any/1, mixed/2]).
            valid(X) when is_boolean(X) -> [];
            valid(_) -> invalid.
            proper(X,Value) when is_list(X) ->
                try length(X) of
                    _ -> Value
                catch
                    error:badarg -> improper
                end;
            proper(_,_) -> not_list.
            check(X) -> proper(X,[]).
            only(X) ->
                case check(X) of
                    [] -> empty;
                    Other -> Other
                end.
            route(left,X) -> choose(fun() -> {left,X} end);
            route(right,X) -> choose(fun() -> {right,X} end).
            choose(F) -> case get(enabled) of true -> F(); false -> disabled end.
            any(F) -> F().
            mixed(left,X) -> uncertain(fun() -> X end);
            mixed(right,X) -> uncertain(X).
            uncertain(F) -> F().
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "type_proof_probe.erl"));
        if (!Body("valid").Any(op => Opcode(op) == IsBoolean)
            || !Body("proper").Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 1)
            || !Body("proper").Any(op => Opcode(op) == Raise)
            || !Body("proper").Any(op => Opcode(op) == GcBifOne && Value(Items(op, "Operands").Skip(1).First()) == 2)
            || Body("only").Count(op => Opcode(op) == Return) != 2
            || !Body("choose").Any(op => Opcode(op) == CallFunTyped)
            || !Body("any").Any(op => Opcode(op) == CallFun)
            || !Body("uncertain").Any(op => Opcode(op) == CallFun))
        {
            throw new InvalidOperationException(WrongGuardFacts);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProductFrame = "Keep the selector live through list failures and remove tuple guards only for closed producers.";

    private static void VerifyProductFrames()
    {
        const string source = """
            -module(product_probe).
            -export([run/2,fold/1,open/3,cells/3,select/2,pattern/1,same/3,guarded/1,split/3,trimmed/1,uncertain/1]).
            run(_R,[{Key,X,Y,Props}|_]) ->
                M=proplists:get_value(data,Props,#{}),
                Z=maps:get(extra,M,none),
                L=case Key of left -> pair(X,Y); right -> triple(X,Y,Z); _ -> [] end,
                consume(L,1,#{}).
            pair(_,_) -> [missing,[],flag].
            triple(_,_,_) -> [{key,test},<<"error">>].
            fold(Key) ->
                R=case Key of first -> pair(a,b); second -> triple(a,b,c); _ -> [] end,
                consume(R,1,#{}).
            consume([[]|T],I,M) -> consume(T,I+1,M);
            consume([{key,V}|T],I,M) -> consume(T,I,M#{key=>expand(V)});
            consume([V|T],I,M) -> consume(T,I+1,M#{I=>expand(V)});
            consume([],_,M) -> M.
            open([[]|T],I,M) -> open(T,I+1,M);
            open([{key,V}|T],I,M) -> open(T,I,M#{key=>expand(V)});
            open([V|T],I,M) -> open(T,I+1,M#{I=>expand(V)});
            open([],_,M) -> M.
            expand(V) -> {value,V}.
            cells(a,[X,Y],_) -> [one(X),two(Y)];
            cells(b,[X|_],_) -> [one(X)];
            cells(c,[_],_) -> [same];
            cells(d,[_],_) -> [same];
            cells(e,[X,_],Z) -> case Z of yes -> [pair(X,a),ok]; _ -> [pair(X,b)] end;
            cells(_,_,_) -> [].
            one(X) -> {first,X}.
            two(X) -> {second,X}.
            same(a,[X,X],_) -> [one(X),two(X)];
            same(b,[X|_],_) -> [one(X)];
            same(_,_,_) -> [].
            select(a,[X]) -> apply_it(fun() -> [if not is_atom(X) -> no; true -> yes end] end);
            select(b,[X]) -> [if not is_atom(X) -> no; true -> case erlang:module_loaded(X) of true -> ok; false -> idle end end];
            select(_,_) -> [].
            apply_it(F) -> F().
            pattern(X) ->
                case lists:reverse(X) of
                    "xy" ++ _ -> io_lib:format("~p",[X]);
                    S -> io_lib:format("~s-~p",[S,X])
                end.
            guarded(X) when is_list(X) ->
                try lists:flatten(X) of
                    L ->
                        case lists:all(fun is_integer/1,L) of
                            true ->
                                E=file:native_name_encoding(),
                                case unicode:characters_to_list(L,E) of
                                    R when is_list(R) ->
                                        case lists:member(1,L) of
                                            true -> found;
                                            false -> {good,L}
                                        end;
                                    {error,_,_} -> invalid
                                end;
                            false -> other
                        end
                catch error:_ -> bad end;
            guarded(_) -> badarg.
            split(a,[_],_) -> [first];
            split(b,[_,_],_) -> [second];
            split(Tag,[_],_) when Tag =:= c; Tag =:= d -> [middle];
            split(e,[_,_],_) -> [first];
            split(f,[_],_) -> [last];
            split(_,_,_) -> [].
            trimmed(X) ->
                case guarded(X) of
                    {good,L} ->
                        R=case {L,os:type()} of
                            {[65|T],{win32,_}} -> T;
                            {_,_} -> L
                        end,
                        case lists:member(65,R) of true -> yes; false -> [] end;
                    Error -> Error
                end.
            uncertain(X) -> arbitrary([X],1,#{}).
            arbitrary([[]|T],I,M) -> arbitrary(T,I+1,M);
            arbitrary([{key,V}|T],I,M) -> arbitrary(T,I,M#{key=>expand(V)});
            arbitrary([V|T],I,M) -> arbitrary(T,I+1,M#{I=>expand(V)});
            arbitrary([],_,M) -> M.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "product_probe.erl"));
        var ops = Body("guarded").Select(Opcode).ToArray();
        int endTry = Array.FindIndex(ops, op => op == TryEnd);
        if (!Frames("run").SequenceEqual([1])
            || !Frames("consume").SequenceEqual([3, 4])
            || Body("consume").Count(op => Opcode(op) == PutMapAssoc) != 2
            || Body("consume").Any(op => Opcode(op) == IsMap || Opcode(op) == IsTaggedTuple)
            || !Body("open").Any(op => Opcode(op) == IsMap)
            || !Body("arbitrary").Any(op => Opcode(op) == IsTaggedTuple)
            || !Frames("pattern").SequenceEqual([1])
            || !Frames("trimmed").SequenceEqual([1])
            || endTry < 1 || ops[endTry - 1] != Move
            || Body("split").Count(op => Opcode(op) == SelectValue) != 3
            || !Body("select").Any(op => Opcode(op) == SelectValue)
            || !Body("cells").Any(op => Opcode(op) == Swap))
        {
            throw new InvalidOperationException(WrongProductFrame);
        }

        IEnumerable<int> Frames(string name) =>
            Body(name).Where(op => Opcode(op) == Allocate).Select(op => (int)Value(Items(op, "Operands").First()));

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPositionRestore = "Restore failed binary matches and keep non-allocating tail arguments in registers.";

    private static void VerifyPositionedScalars()
    {
        const string source = """
            -module(scalar_probe).
            -export([integer/3,real/3,unbounded/3,skip/1,partial/1,pack/1,reduce/1,assemble/2]).
            assemble(A,B) -> {A,{A,action,[]},ok,[A] ++ B}.
            integer(get, <<I:16/signed>>, _) -> I;
            integer(get, B, _) -> erlang:error({short, 99, B});
            integer(set, none, _) -> <<0:16>>;
            integer(set, I, _) when -1*(1 bsl 15) < I andalso I < (1 bsl 15) -> <<I:16/signed>>.
            real(get, <<S:1,255:8,_:23>>, _) -> choose(S,positive,negative);
            real(get, <<F:32/float>>, _) -> F;
            real(get, B, _) -> erlang:error({short, 101, B});
            real(set, zero, _) -> <<0.0:32/float>>;
            real(set, high, _) -> <<0:1,255:8,0:23>>;
            real(set, F, _) when is_float(F) -> <<F:32/float>>.
            choose(0,X,_) -> X;
            choose(_,_,Y) -> Y.
            unbounded(get, <<V:16>>, _) -> V;
            unbounded(get, B, _) -> erlang:error({short, 100, B});
            unbounded(set, zero, _) -> <<0:16>>;
            unbounded(set, B, _) when is_binary(B) -> B.
            skip(<<_:3/binary, R/binary>>) -> R;
            skip(_) -> short.
            partial(<<_:4,R/binary>>) -> R;
            partial(_) -> short.
            pack(V) -> send_it({request,self(),V}).
            send_it(X) -> X.
            reduce(V) -> lists:foldl(fun sum/2,V,[1,2,3]).
            sum(A,B) -> A+B.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "scalar_probe.erl"));
        var constructors = Body("assemble").Select(Opcode).Where(op => op is PutTuple or PutList);
        if (!constructors.SequenceEqual(new byte[] { PutList, PutTuple, PutTuple })
            || Body("integer").Count(op => Opcode(op) == GetBinaryPosition) != 1
            || Body("integer").Count(op => Opcode(op) == SetBinaryPosition) != 2
            || Body("real").Count(op => Opcode(op) == SetBinaryPosition) != 3
            || Body("real").Count(op => Opcode(op) == GetBinaryFloat) != 1
            || Body("unbounded").Any(op => Opcode(op) == GetBinaryPosition)
            || new[] { "integer", "real", "pack", "skip", "reduce" }.Any(name =>
                Body(name).Any(op => Opcode(op) is Allocate or AllocateHeap))
            || !Body("reduce").Any(op => Opcode(op) == Swap)
            || !Body("pack").Any(op => Opcode(op) == BifZero))
        {
            throw new InvalidOperationException(WrongPositionRestore);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScalarDomain = "Retain open selector failures and fold only suitable integer fields.";

    private static void VerifyClosedScalarDomains()
    {
        const string source = """
            -module(domain_probe).
            -export([value/1,head/1,public/1,empty/2,mode/3,wide/3,small/3,convert/3,alias/3,read/2]).
            value(X) -> pick(X < 5).
            pick(true) -> 31;
            pick(false) -> 49.
            public(true) -> 31;
            public(false) -> 49.
            head(<<V:1,_:7>>) -> choose(V,start,stop).
            choose(0,A,_) -> A;
            choose(1,_,B) -> B.
            empty(<<>>, D) -> D;
            empty(B,_) -> consume(B).
            consume(B) -> {ok,B}.
            mode(<<>>,first,#{key:=one}) -> a;
            mode(<<>>,second,#{key:=one}) -> b;
            mode(<<>>,_,_) -> a;
            mode(B,_,_) -> consume(B).
            wide(set,zero,_) -> <<0:34/unit:8>>;
            wide(K,X,O) -> convert(K,X,O).
            small(set,zero,_) -> <<0:32/unit:8>>;
            small(K,X,O) -> convert(K,X,O).
            convert(get,B,#{list:=yes}) when is_binary(B) -> binary_to_list(B);
            convert(get,B,_) when is_binary(B) -> B;
            convert(get,B,_) -> erlang:error({invalid,22,B});
            convert(set,zero,_) -> <<>>;
            convert(set,B,_) -> iolist_to_binary(B).
            alias(set,zero,_) -> <<1>>;
            alias(set=K,X,O) -> <<_,_/binary>> = convert(K,X,O);
            alias(get=K,<<_,_/binary>>=X,O) -> convert(K,X,O);
            alias(get,X,_) -> erlang:error({invalid,33,X}).
            read(X,C) ->
                RE="(.)(.)(.)(.)(.)(.)",
                {match,[A,B,D,E,F,G]}=re:run(X,RE,[{capture,all_but_first,binary}]),
                Key=consume(A),
                {entry,Key,combine(input,B,C),combine(D,Key,C),pair(E,C),pair(F,C),pair(G,last)}.
            combine(A,B,C) -> {A,B,C}.
            pair(A,B) -> {A,B}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "domain_probe.erl"));
        if (Body("choose").Count(op => Opcode(op) == ExactEqualTest) != 1
            || !Body("pick").Any(op => Opcode(op) == ExactEqualTest)
            || !Body("public").Any(op => Opcode(op) == SelectValue)
            || !Body("alias").Any(op => Opcode(op) == StartBinaryMatchKnown)
            || !Body("wide").Any(op => Opcode(op) == CreateBinary)
            || Body("small").Any(op => Opcode(op) == CreateBinary)
            || !Body("read").Any(op => Opcode(op) == TrimFrame)
            || Body("mode").Count(op => Opcode(op) == GetMapElements) != 1
            || new[] { "mode", "empty", "convert" }.Any(name => Body(name).Any(op => Opcode(op) is Allocate or AllocateHeap)))
        {
            throw new InvalidOperationException(WrongScalarDomain);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCapturedWidth = "Keep cursor positions, byte alignment and checked list generators across captured widths.";

    private static void VerifyCapturedWidths()
    {
        const string source = """
            -module(segments_probe).
            -export([pack/3,clock/3,fmt/3,loose/2,reduce/1]).
            pack(send,empty,_) -> <<0:24>>;
            pack(read,<<W:8,B/binary>>,_) when 1 == W, 3 == byte_size(B); 2 == W, 6 == byte_size(B) ->
                list_to_tuple([X || <<X:W/unit:8>> <= B]);
            pack(read,<<W:8,B/binary>>,_) when 2 < W, W < 255 -> {W,B};
            pack(read,B,_) -> error({width,B});
            pack(send,{W,B},_) when 0 < W, W < 255 -> <<W:8,B/binary>>;
            pack(send,T,_) ->
                L=tuple_to_list(lists:last(T)),
                W=length(L) div 3,
                B= << <<X:W/unit:8>> || X <- L >>,
                <<W:8,B/binary>>.
            loose(L,W) -> << <<X:W/unit:8>> || X <- L >>.
            clock(read,<<V:16>>,_) ->
                K=base(1 == V bsr 15),
                calendar:gregorian_seconds_to_datetime(V + K);
            clock(read,B,_) -> error({invalid,B});
            clock(send,{{_A},{_B}}=D,_) when {{0},{0}} =< D, D < {{8},{9}} ->
                S=segments_probe:reduce(D),
                V=S-base(S < 400),
                0=V bsr 16,
                <<V:16>>;
            clock(send,empty,_) -> <<0:16>>.
            reduce({{X},{Y}}) -> X*100+Y.
            base(true) -> 100;
            base(false) -> 400.
            fmt(read,B,C) when is_binary(B) -> check(B,C);
            fmt(read,B,_) -> error({invalid,B});
            fmt(send,empty,_) -> <<>>;
            fmt(send,{line,A,B,I,T},_) when (A == a orelse A == b),is_integer(I),0 =< I,
                (T == r orelse T == s),(T /= s orelse A /= b) ->
                iolist_to_binary([atom_to_list(A),":",B,integer_to_list(I),atom_to_list(T)]);
            fmt(send,D,C) ->
                B=iolist_to_binary(D),
                {line,_,_,_,_}=check(B,C),
                B.
            check(B,C) -> {line,a,B,C,r}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "segments_probe.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        var binary = types.FirstOrDefault(entry => (byte)Property(entry, "SizeUnit") == BitSyntaxDefaults.BinaryUnit);
        if (binary is null || types.Count(entry => (int)Property(entry, "TypeUnion") == (int)Property(binary, "TypeUnion")) != 2
            || !Body("pack").Any(op => Opcode(op) == TrimFrame)
            || Body("pack").Count(op => Opcode(op) == StartBinaryMatch) != 1
            || !Body("-pack/3-lc$^0/1-1-").Any(op => Opcode(op) == StartBinaryMatchKnown)
            || !Body("-pack/3-lbc$^1/2-0-").Any(op => Opcode(op) == CreateBinary)
            || !Body("loose").Any(op => Opcode(op) == IsNil)
            || Body("fmt").Count(op => Opcode(op) == Swap) != 2
            || Body("clock").Count(op => Opcode(op) == SetBinaryPosition) != 2
            || !Body("clock").Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongCapturedWidth);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongEntryRange = "Use only proved entry facts and preserve live tuple arguments.";

    private static void VerifyPrivateEntryBounds()
    {
        const string source = """
            -module(entry_probe).
            -export([bits/1,public/1,mixed/2,check/1,send/1,build/3,share/2,cross/2,keep/1,make/1,pass/2,known/1,unknown/2]).
            bits(X) -> select(X band 32).
            select(0) -> a; select(32) -> b.
            public(0) -> a; public(32) -> b.
            mixed(1,X) -> loose(X band 32);
            mixed(_,X) -> loose(X).
            loose(0) -> a; loose(32) -> b.
            check(L) -> lists:all(fun({_,X}) -> is_integer(X); (_) -> false end,L).
            send(L) -> lists:foreach(fun(P) -> exit(P,normal) end,L).
            build(A,B,C) -> pair({left,A},{right,B,C}).
            share(A,B) -> pair({left,A},{right,A,B}).
            cross(A,B) -> pair({left,B},{right,A}).
            pair(A,B) -> {B,A}.
            keep(X) -> lists:filter(fun erlang:is_atom/1,X).
            make(X) -> pick(keep(X),X).
            pick([],X) -> [all|X]; pick(_,X) -> X.
            pass(T,V) -> store(T,V).
            store(X,[]) -> {empty,X}; store(_,V) -> V.
            known(X) -> field(X+2).
            field(N) -> <<3,4,N:16>>.
            unknown(K,V) -> case K of a -> open(V+2); b -> open(V) end.
            open(N) -> <<3,4,N:16>>.
            """;
        object code = ReadExportReferences(CodeGeneration.CompileBeamModule(source, "entry_probe.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        var moves = Body("-send/1-fun-0-").Where(op => Opcode(op) is Move or Allocate).Select(Opcode);
        if (Index("select", SelectValue, 0) is not int mask
            || (long)Property(types[mask], "Minimum") != 0 || (long)Property(types[mask], "Maximum") != 32
            || Index("public", SelectValue, 0) != null || Index("loose", SelectValue, 0) != null
            || Index("pick", IsNil, 1) == null || Index("store", IsNil, 1) != null
            || !TypedField("field") || TypedField("open")
            || Body("build").Any(op => Opcode(op) == Move)
            || !Body("-check/1-fun-0-").Any(op => Opcode(op) == BifOne)
            || !moves.SequenceEqual([Allocate, Move]))
        {
            throw new InvalidOperationException(WrongEntryRange);
        }

        int? Index(string name, byte opcode, int position)
        {
            var operand = Items(Body(name).Single(op => Opcode(op) == opcode), "Operands").ElementAt(position);

            return operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) as int?;
        }

        bool TypedField(string name) => Items(Body(name).Single(op => Opcode(op) == CreateBinary), "Operands")
            .Any(item => item.GetType().GetProperty("TypeIndex")!.GetValue(item) is int);

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOrderedScan = "Keep the original cursor through rejected guards and close only proven field tables.";

    private static void VerifyOrderedScanBounds()
    {
        const string source = """
            -module(scan_probe).
            -export([start/1,take/2,encode/2,raw/1]).
            start(L) -> first(L,[]).
            first([X|T],A) when 65=<X,X=<70;48=<X,X=<57 -> take(T,[X|A]);
            first(_,_) -> failed.
            take([X|T],A) when 65=<X,X=<70;48=<X,X=<57;X==45 -> take(T,[X|A]);
            take([42|T],A) -> {list_to_atom(lists:reverse(A)),T};
            take(_,_) -> failed.
            encode([],A) -> lists:reverse(A);
            encode([33,X,Y|T],A) -> encode([digit(X)*8+digit(Y)|T],A);
            encode([H|T],A) when 65=<H,H=<70;48=<H,H=<57 -> encode(T,[H|A]);
            encode([H|T],A) when H==45;H==46 -> encode(T,[H|A]);
            encode([H|T],A) when 0=<H,H=<63 ->
                {X,Y}=parts(H),
                encode(T,[Y,X,33|A]);
            encode([_|_],_) -> failed.
            digit(X) when X>=48, X=<55 -> X-48.
            parts(H) when H<64 ->
                <<X:3,Y:3>> = <<H:6>>,
                {to_char(X),to_char(Y)}.
            to_char(X) when 0=<X,X=<4 -> X+48;
            to_char(5) -> 97;
            to_char(6) -> 98;
            to_char(7) -> 99.
            raw(X) when 0=<X,X=<4 -> X+48;
            raw(5) -> 97;
            raw(6) -> 98;
            raw(7) -> 99.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "scan_probe.erl"));
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        if (!Body("parts").Any(op => Opcode(op) == StartBinaryMatchKnown)
            || !Body("parts").Any(op => Opcode(op) == BadMatch)
            || !Body("encode").Any(op => Opcode(op) == TrimFrame)
            || Body("first").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !Body("take").Any(op => Opcode(op) == NumericEqualTest)
            || Body("raw").Count(op => Opcode(op) == IsGreaterOrEqual) < 2
            || Body("to_char").Count(op => Opcode(op) == IsGreaterOrEqual) != 1
            || !Body("to_char").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongOrderedScan);
        }

        var entry = Items(Body("to_char").Single(op => Opcode(op) == SelectValue), "Operands").First();
        if (Property(entry, "TypeIndex") is not int index || (long)Property(types[index], "Minimum") != 5
            || (long)Property(types[index], "Maximum") != 7)
        {
            throw new InvalidOperationException(WrongOrderedScan);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedPair = "Elide only proven pair checks, preserve failure values and share disjoint prefix tests.";

    private static void VerifyProjectedPairCalls()
    {
        const string source = """
            -module(pair_probe).
            -export([classify/1,pick/1,step/2,fold/2,unsafe/2,open/1,partition/3,overlap/3]).
            classify(X) ->
                case category(X) of
                    {red,A} -> apply_one(A,red);
                    {blue,A} -> apply_one(A,blue);
                    {gray,A} -> apply_two(A,gray);
                    {skip,A} -> {skip,A};
                    {K,V} -> {K,V}
                end.
            category([0|T]) -> category(T);
            category([H|T]) -> {list_to_atom([H|T]),T};
            category(_) -> {skip,empty}.
            apply_one(A,B) -> {one,B,A}.
            apply_two(A,B) -> {two,B,A}.
            pick(X) ->
                case split(X) of
                    [A,B] -> {A,B};
                    [A] -> {A,missing}
                end.
            split(X) -> X.
            step([1|T],A) ->
                {U,V}=pair(T,[2|A]),
                deliver(U,V);
            step(X,A) ->
                case pair(X,A) of
                    {[3|T],S} ->
                        {U,V}=pair(T,[4|S]),
                        deliver(U,V);
                    {R,S} -> {R,S}
                end.
            pair(X,Y) -> {X,Y}.
            deliver(X,Y) -> {got,X,Y}.
            fold(X,A) ->
                case pair(X,[]) of
                    {[7|T],V} -> fold(T,[[stop],V|A]);
                    {R,V} -> {R,lists:reverse(lists:append([V|A]))}
                end.
            unsafe([1|T],A) ->
                {U,V}=unknown(T,[2|A]),
                deliver(U,V);
            unsafe(X,A) ->
                case pair(X,A) of
                    {[3|T],S} ->
                        {U,V}=pair(T,[4|S]),
                        deliver(U,V);
                    {R,S} -> {R,S}
                end.
            unknown([],_) -> no;
            unknown(T,A) -> {T,A}.
            open(X) ->
                case external_tag(X) of
                    {red,A} -> apply_one(A,red);
                    {blue,A} -> apply_one(A,blue);
                    {gray,A} -> apply_two(A,gray);
                    {K,V} -> {K,V}
                end.
            external_tag(X) -> {X,1}.
            partition([],A,B) -> {lists:reverse(B),lists:reverse(A)};
            partition(["aa"++V|T],A,B) -> partition(T,[{one,V}|A],B);
            partition(["ab"++V|T],A,B) -> partition(T,[{two,V}|A],B);
            partition(["cd"|T],A,B) -> partition(T,[{three,""}|A],B);
            partition([H|T],A,B) -> partition(T,[A],[H|B]).
            overlap([],A,B) -> {lists:reverse(B),lists:reverse(A)};
            overlap(["a"++V|T],A,B) -> overlap(T,[{one,V}|A],B);
            overlap(["ab"++V|T],A,B) -> overlap(T,[{two,V}|A],B);
            overlap([H|T],A,B) -> overlap(T,[A],[H|B]).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_probe.erl"));
        if (Body("classify").Count(op => Opcode(op) == SelectValue) != 1
            || Body("classify").Count(op => Opcode(op) == TailLocalCallWithFrame) != 2
            || Body("classify").Any(op => Opcode(op) is IsTuple or TestArity)
            || Body("open").Any(op => Opcode(op) == SelectValue)
            || Body("step").Count(op => Opcode(op) == Swap) != 3
            || !Body("fold").Any(op => Opcode(op) == TrimFrame)
            || !Body("unsafe").Any(op => Opcode(op) == BadMatch)
            || !Body("pick").Any(op => Opcode(op) == CaseEnd)
            || Body("pick").Count(op => Opcode(op) == GetList) != 2
            || Body("partition").Count(op => Opcode(op) == SelectValue) != 2
            || Body("overlap").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongProjectedPair);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScanState = "Preserve the original cursor on failure and narrow only closed recursive input domains.";

    private static void VerifyClosedScanState()
    {
        const string source = """
            -module(cursor_probe).
            -export([read/2,open/4,labels/1]).
            read([], A) -> {lists:reverse(A), none};
            read(L=[5|_], A) -> {lists:reverse(A)++L, aside};
            read([8|T], A) -> {T, split(lists:reverse(A), 2, [], [])};
            read([H|T], A) -> read(T,[H|A]).
            split([], 2, A, []) -> {lists:reverse(A), missing};
            split([], 4, A, X) -> {X,lists:reverse(A)};
            split([1|_], 2, [], []) -> bad;
            split([1|T], 2, A, []) -> split(T,4,[],lists:reverse(A));
            split([H|T], S, A, X) -> split(T,S,[H|A],X).
            open([], 2, A, []) -> {lists:reverse(A), missing};
            open([], 4, A, X) -> {X,lists:reverse(A)};
            open([1|_], 2, [], []) -> bad;
            open([1|T], 2, A, []) -> open(T,4,[],lists:reverse(A));
            open([H|T], S, A, X) -> open(T,S,[H|A],X).
            labels(L) ->
                case flags(L,[],0,[],[]) of
                    {R,Parts,[2,2]} -> {R,lists:reverse(lists:append(Parts))};
                    {R,Parts,[_X|_T]} -> {R,lists:append(lists:reverse(Parts))}
                end.
            flags([X|T],P,N,L,S) when 10=<X,X=<15 ->
                flags(T,[X|P],N bor 2,L,S);
            flags([X|T],P,N,L,S) when 30=<X,X=<35; 20=<X,X=<25 ->
                flags(T,[X|P],N bor 8,L,S);
            flags([4|T],P,N,L,S) when N=/=0 ->
                flags(T,[4|P],N,L,S);
            flags([5|T],P,N,L,S) when N=/=0 ->
                flags(T,[],0,[[6],P|L],[N|S]);
            flags(T,P,N,L,S) -> {T,[P|L],[N|S]}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cursor_probe.erl"));
        if (!Body("read").Any(op => Opcode(op) == SelectValue)
            || !Body("read").Any(op => Opcode(op) == TrimFrame)
            || Opcode(Body("split").First(op => Opcode(op) is IsNil or IsNonemptyList)) != IsNonemptyList
            || Body("open").Count(op => Opcode(op) == IsNil) <= Body("split").Count(op => Opcode(op) == IsNil)
            || Body("flags").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || Body("flags").Count(op => Opcode(op) == GcBifTwo) != 2
            || Body("labels").Any(op => Opcode(op) is IsTuple or TestArity))
        {
            throw new InvalidOperationException(WrongScanState);
        }

        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        foreach (var op in Body("flags").Where(op => Opcode(op) == GcBifTwo))
        {
            var operand = Items(op, "Operands").ElementAt(3);
            if (Property(operand, "TypeIndex") is not int index
                || (long)Property(types[index], "Minimum") != 0 || (long)Property(types[index], "Maximum") != 10)
            {
                throw new InvalidOperationException(WrongScanState);
            }
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedCases = "Preserve selector and badmatch values. Do not trim a slot used only on a sibling path.";

    private static void VerifyProjectedProductCases()
    {
        const string source = """
            -module(product_probe).
            -export([choose/2,suffix/1,direct/2,wrapped/1,build/2,unknown/1]).
            choose(X,M) ->
                case pair(X) of
                    {bad,E} -> {bad,E};
                    {[7|T],A} ->
                        {Z,N}=parts(T,[]),
                        {Z,A,list_to_integer(N)};
                    {R,A} when M==first -> {R,A,11};
                    {R,A} when M==second -> {R,A,22}
                end.
            pair(X) -> {X,ok}.
            parts(T,A) -> {A,T}.
            suffix(X) ->
                case initial(X) of
                    {bad,E} -> {bad,E};
                    {[],[]} -> {default,[]};
                    {[4|T],A} ->
                        case transform(T,[]) of
                            {bad,E} -> {bad,E};
                            S -> {A,[4|S]}
                        end;
                    {[6|T],A} ->
                        case transform(T,[]) of
                            {bad,E} -> {bad,E};
                            S -> {A,[6|S]}
                        end;
                    {[],A} -> {A,[]}
                end.
            initial(none) -> {[],[]};
            initial(X) -> {X,keep}.
            transform([],_) -> {bad,empty};
            transform(T,_) -> lists:reverse(T).
            direct([8,9|T],M) ->
                case triple(T,M) of
                    {L,A,B} ->
                        case suffix(L) of
                            {bad,E} -> {bad,E};
                            {Y,Z} -> {M,A,B,Y,Z}
                        end;
                    {bad,E} -> {bad,E}
                end;
            direct(_,_) -> failed.
            triple([0],_) -> {bad,zero};
            triple(L,M) -> {L,M,found}.
            wrapped(X) -> stage(X,extra).
            stage([2|T],M) ->
                case pair(T) of
                    {bad,E} -> {bad,E};
                    {P,Q} ->
                        case triple(P,M) of
                            {L,A,B} ->
                                case initial(L) of
                                    {bad,E} -> {bad,E};
                                    {[],[]} -> {M,Q,A,B,none};
                                    {[],Z} -> {M,Q,A,B,Z}
                                end;
                            {bad,E} -> {bad,E}
                        end
                end.
            build(X,M) ->
                case fields(X) of
                    [F,G] ->
                        {U,V}=pair(F),
                        {C,A,B}=triple(G,M),
                        {D,P}=pair(C),
                        H=tail(D),
                        {M,U,V,A,B,P,H};
                    [G] ->
                        {C,A,B}=triple(G,M),
                        {D,P}=pair(C),
                        H=tail(D),
                        {M,left,right,A,B,P,H}
                end.
            fields(X) -> X.
            tail(D) -> D.
            unknown(X) -> case fields(X) of {bad,E} -> {bad,E}; {A,B} -> {B,A} end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "product_probe.erl"));
        if (!Body("choose").Any(op => Opcode(op) == SelectValue)
            || !Body("suffix").Any(op => Opcode(op) == SelectValue)
            || !Body("direct").Any(op => Opcode(op) == SelectTupleArity)
            || Body("stage").Count(op => Opcode(op) == CaseEnd) != 2
            || Body("build").Count(op => Opcode(op) == BadMatch) != 2
            || Body("build").Any(op => Opcode(op) == TrimFrame)
            || !Body("build").Any(op => Opcode(op) == Swap)
            || !Body("unknown").Any(op => Opcode(op) == CaseEnd))
        {
            throw new InvalidOperationException(WrongProjectedCases);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRetiredStackArgument = "Drop the last root after its final argument load and retain it if the tail call reads it again.";

    private static void VerifyRetiredStackArgument()
    {
        const string source = """
            -module(retire_probe).
            -export([fold/1,fill/2,signal/1,keep/2]).
            fold(X) ->
                F=fun(V,A) -> [V|A] end,
                Values=source(X),
                final(lists:foldl(F, [], Values)).
            source(X) -> X.
            final(X) -> {result,X}.
            fill(Cs,L) ->
                Z=lists:duplicate(lists:sum(Cs) div 4,0),
                lists:reverse(Z ++ L).
            signal(To) ->
                source(start),
                To ! {self(),hello},
                final(done).
            keep(X,L) ->
                Z=source(X),
                H=lists:append(Z,L),
                finish(H,L).
            finish(H,L) -> {H,L}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "retire_probe.erl"));
        if (Body("keep").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongRetiredStackArgument);
        }

        foreach (string name in new[] { "signal", "fill", "fold" })
        {
            var body = Body(name);
            int trim = Array.FindIndex(body, op => Opcode(op) == TrimFrame);
            if (trim < 1 || Opcode(body[trim - 1]) != Move
                || Value(Items(body[trim], "Operands").First()) != 1
                || Value(Items(body[trim], "Operands").Last()) != 0)
            {
                throw new InvalidOperationException(WrongRetiredStackArgument);
            }
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongEntryClosureArguments = "Reserve the input before the closure and keep the captured input in its original X register until the first call.";

    private static void VerifyEntryClosureArguments()
    {
        const string source = """
            -module(entry_capture_probe).
            -export([walk/1, group/1, live/1]).
            walk(Key) ->
                F=fun(V,A) -> {V,A,Key} end,
                visit(Key, left, right, F, dict:new()).
            visit(Key,L,R,F,D) -> {Key,F(L,R),dict:size(D)}.
            group(Pairs) ->
                dict:to_list(lists:foldl(fun({K,V},A) -> dict:append(K,V,A) end,
                                         dict:new(),Pairs)).
            live(Key) ->
                D=dict:new(),
                F=fun(V) -> {Key,D,V} end,
                F(ok).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "entry_capture_probe.erl"));
        foreach (string name in new[] { "walk", "group" })
        {
            var body = Body(name);
            int make = Array.FindIndex(body, op => Opcode(op) == MakeFun);
            var closure = Items(body[make], "Operands").ToArray();
            if (Value(Items(body[make - 1], "Operands").Last()) != 1 || Value(closure[1]) != 0
                || name == "walk" && (string)Property(closure.Last(), "Kind") != "x")
            {
                throw new InvalidOperationException(WrongEntryClosureArguments);
            }
        }

        var walk = Body("walk");
        int producer = Array.FindIndex(walk, op => Opcode(op) == ExternalCall);
        var order = walk.Skip(producer + 1).TakeWhile(op => Opcode(op) == Move)
            .Select(op => (int)Value(Items(op, "Operands").Last()));
        var live = Body("live").Single(op => Opcode(op) == MakeFun);
        if (!order.SequenceEqual(new[] { 2, 3, 1, 4, 0 })
            || Items(live, "Operands").Skip(3).Any(item => (string)Property(item, "Kind") != "y"))
        {
            throw new InvalidOperationException(WrongEntryClosureArguments);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedRows = "Lift nested row projections separately and keep the bad-generator edge on unproven inputs.";

    private static void VerifyNestedRowLoops()
    {
        const string source = """
            -module(row_projection_probe).
            -export([split/1,keep/1,unchecked/1]).
            split(Dict) ->
                [{K, R} || {K,Vs} <- maps:to_list(Dict),
                           R <- [[{H,T} || [H|T] <- Vs]]].
            keep(Dict) ->
                [{K,R} || {K,Vs} <- maps:to_list(Dict),
                          R <- [[V || {_,_} = V <- Vs]]].
            unchecked(Pairs) ->
                [{K,R} || {K,Vs} <- Pairs,
                          R <- [[V || {_,_} = V <- Vs]]].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "row_projection_probe.erl"));
        var functions = Items(code, "Functions").Where(item => Convert.ToInt32(Property(item, "Arity")) == 1)
            .ToDictionary(item => (string)Property(item, "Name"));
        foreach (string owner in new[] { "keep", "split" })
        {
            if (!functions.TryGetValue($"-{owner}/1-lc$^0/1-1-", out var inner)
                || !functions.TryGetValue($"-{owner}/1-lc$^1/1-0-", out var outer)
                || !Has(inner, IsNil) || Has(outer, IsNil) || !Has(outer, Swap)
                || !Has(inner, owner == "keep" ? TestArity : GetList))
            {
                throw new InvalidOperationException(WrongNestedRows);
            }
        }

        if (!Has(functions["unchecked"], IsNil))
        {
            throw new InvalidOperationException(WrongNestedRows);
        }

        bool Has(object function, byte opcode)
        {
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).Any(op => Opcode(op) == opcode);
        }
    }

    private const string WrongFilterFrame = "Save only the captured inputs and the list cell, and preserve the failure edge for a non-boolean predicate.";

    private static void VerifyCapturedFilterFrames()
    {
        const string source = """
            -module(captured_filter_probe).
            -export([pairs/3,without/2,dead/1,unknown/2]).
            pairs(Xs,A,B) ->
                [X || X <- Xs, between(X,A,B)].
            between(X,A,B) when X > A, X < B -> true;
            between(_,_,_) -> false.
            without(Xs,K) ->
                [X || X <- Xs, K /= key(X)].
            key({H,_}) -> H.
            dead(Xs) ->
                [X || X <- Xs,
                      not is_process_alive(X)].
            unknown(Xs,A) ->
                [X || X <- Xs, maybe_keep(X,A)].
            maybe_keep(a,A) -> A;
            maybe_keep(_,_) -> true.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "captured_filter_probe.erl"));
        var pairs = Body("-pairs/3-lc$^0/1-0-");
        var without = Body("-without/2-lc$^0/1-0-");
        var dead = Body("-dead/1-lc$^0/1-0-");
        if (Width(pairs) != 4 || !pairs.Any(op => Opcode(op) == ExactEqualTest)
            || Width(without) != 3 || !without.Any(op => Opcode(op) == NumericEqualTest)
            || !pairs.Any(op => Opcode(op) == TrimFrame) || !without.Any(op => Opcode(op) == TrimFrame)
            || Width(dead) != 2 || !dead.Any(op => Opcode(op) == SelectValue)
            || !Body("-unknown/2-lc$^0/1-0-").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongFilterFrame);
        }

        static int Width(object[] body) => (int)Value(Items(body.First(op => Opcode(op) == Allocate), "Operands").First());

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTailCopies = "Order tuple projections and argument cycles after protecting all displaced values.";

    private static void VerifyTailCopyCycles()
    {
        const string source = """
            -module(copy_cycle_probe).
            -export([rotate/4, unpack/1, pass/4, identity/3, pair/2]).
            rotate(A,B,C,D) when is_list(D) -> join(A,B,C,D);
            rotate(A,B,C,D) -> join(B,C,D,[{tag,A},{old,true}]).
            join(A,B,C,D) -> {A,B,C,D}.
            unpack(Ps) -> dict:to_list(lists:foldl(fun({K,V},D) -> dict:append(K,V,D) end,dict:new(),Ps)).
            pass(A,B,C,D) -> pack(node(), A,B,C,D).
            pack(N,A,B,C,D) -> {N,A,B,C,D}.
            identity(A,B,C) -> join(self(),A,B,C).
            pair(A,B) -> join(node(),A,B,A).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "copy_cycle_probe.erl"));
        var rotate = Body("rotate").Where(op => Opcode(op) == Swap)
            .SelectMany(op => Items(op, "Operands")).Select(operand => (int)Value(operand));
        if (!rotate.SequenceEqual(new[] { 2, 1, 3, 2, 0, 3 })
            || Body("-unpack/1-fun-0-").Count(op => Opcode(op) == Swap) != 2
            || Body("pass").Count(op => Opcode(op) == Move) != 4
            || Body("identity").Count(op => Opcode(op) == Move) != 3
            || Body("pair").Count(op => Opcode(op) == Swap) != 2)
        {
            throw new InvalidOperationException(WrongTailCopies);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFoldBranches = "Allocate after both record checks and release the projected value before replacing the field.";

    private static void VerifyRecordFoldAlternatives()
    {
        const string source = """
            -module(fold_branch_probe).
            -export([update/3,check/2]).
            -record(state, {id, entries, seen}).
            update(_,false,S) -> S;
            update(Op,{_,_}=Pair,#state{entries=D}=S) ->
                S#state{entries=maps:fold(fun(K,V,A) -> action(Op,Pair,K,V,A) end,D,D)}.
            action(Op,Pair,K,V,A) -> maps:put(K,{Op,Pair,V},A).
            check(K,#state{seen=Set}=S) ->
                case sets:is_element(K,Set) of
                    false ->
                        erlang:put(observed,K),
                        S#state{seen=sets:add_element(K,Set)};
                    true -> S
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "fold_branch_probe.erl"));
        var update = Body("update");
        var check = Body("check");
        int make = Array.FindIndex(update, op => Opcode(op) == MakeFun);
        int test = Array.FindIndex(update, op => Opcode(op) == IsTaggedTuple);
        int allocation = Array.FindIndex(update, op => Opcode(op) == AllocateHeap);
        if (test < 0 || allocation <= test || make <= allocation
            || Value(Items(update[allocation], "Operands").First()) != 1
            || Items(update[make], "Operands").Skip(3).Any(op => (string)Property(op, "Kind") != "x")
            || !check.Any(op => Opcode(op) == CaseEnd)
            || !check.Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 2))
        {
            throw new InvalidOperationException(WrongFoldBranches);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordMapFold = "Keep default lookup failure distinct from a bad map and postpone the closure frame until the selected branch.";

    private static void VerifyRecordMapFold()
    {
        const string source = """
            -module(record_map_probe).
            -export([start/3,open/3,other/3,select/3]).
            -record(row,{id,entries}).
            start(K,V,S) -> push(K,V,ensure(S)).
            ensure(#row{}=S) -> S.
            push(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(K,D,[])],D)}.
            open(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(K,D,[])],D)}.
            other(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(V,D,[])],D)}.
            select(_,Acc,"go") -> {value,lists:foldl(fun keep/2,Acc,lists:seq(1,3))};
            select(_A,Acc,_B) -> {value,Acc}.
            keep(X,A) -> [X|A].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_map_probe.erl"));
        var push = Body("push");
        var open = Body("open");
        var select = Body("select");
        if (push.Any(op => Opcode(op) is Allocate or AllocateHeap or IsTaggedTuple)
            || !open.Any(op => Opcode(op) == IsTaggedTuple)
            || !open.Any(op => Opcode(op) == IsMap)
            || !open.Any(op => Opcode(op) == GetMapElements)
            || !push.Any(op => Opcode(op) == PutMapAssoc)
            || !select.Any(op => Opcode(op) == AllocateHeap)
            || !select.Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 2))
        {
            throw new InvalidOperationException(WrongRecordMapFold);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStackCallOrder = "Read the saved argument before overwriting it and leave the X0 replacement next to the tail call.";

    private static void VerifyStackCallOrder()
    {
        const string source = """
            -module(stack_call_probe).
            -export([mid/2,last/3,many/4,same/2,first/3,project/2,partial/2,render/1]).
            mid({K,Pairs},D) -> dict:store(K,[V || {_,V} <- Pairs],D).
            last(K,D,L) -> pack(K,D,lists:reverse(L)).
            many(K,D,L,V) -> pack(K,D,lists:reverse(L),V).
            same(K,L) -> pack(K,lists:reverse(L),K).
            first(K,L,D) -> pack(lists:reverse(L),K,D).
            project({K,_}=Pair,D) -> pack(lists:keyfind(K,1,D),Pair,D).
            partial(Key,Value) -> case read(Key) of {item,V} -> {ok,pack(V,Value,[])}; Other -> Other end.
            read(K) -> get(K).
            pack(A,B,C) -> {A,B,C}.
            pack(A,B,C,D) -> {A,B,C,D}.
            render(S) -> X=lists:reverse(S), lists:flatten(io_lib:format("~p~p",[lists:reverse(X),X])).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "stack_call_probe.erl"));
        var project = Body("project");
        int field = Array.FindIndex(project, op => Opcode(op) == GetTupleElement);
        var render = Body("render");
        int trim = Array.FindIndex(render, op => Opcode(op) == TrimFrame);
        if (trim < 2 || Opcode(render[trim - 1]) != PutList || Opcode(render[trim + 1]) != Move
            || !Destinations("mid").SequenceEqual(new[] { 1, 2, 0 })
            || !Destinations("last").SequenceEqual(new[] { 1, 2, 0 })
            || !Destinations("same").SequenceEqual(new[] { 1, 2, 0 })
            || !Destinations("many").SequenceEqual(new[] { 2, 3, 1, 0 })
            || field < 0 || Opcode(project[field + 1]) != Move
            || (string)Property(Items(project[field + 1], "Operands").First(), "Kind") != "x"
            || Value(Items(project[field + 1], "Operands").First()) != 1
            || Value(Items(project[field + 1], "Operands").Last()) != 2)
        {
            throw new InvalidOperationException(WrongStackCallOrder);
        }

        IEnumerable<int> Destinations(string name)
        {
            return Body(name).TakeWhile(op => Opcode(op) is not (TailLocalCallWithFrame or TailExternalCallWithFrame))
                .Where(op => Opcode(op) == Move).TakeLast(name == "many" ? 4 : 3)
                .Select(op => (int)Value(Items(op, "Operands").Last()));
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPairCapture = "Propagate a proven captured pair without narrowing shadowed, exported or mixed inputs.";

    private static void VerifyPairCapture()
    {
        const string source = """
            -module(pair_capture_probe).
            -export([fold/3,open/5,shadow/2,mixed/2,direct/1]).
            -record(bucket,{data}).
            fold(_,none,S) -> S;
            fold(Op,{_,_}=Pair,#bucket{data=D}=S) ->
                S#bucket{data=maps:fold(fun(K,Vs,A) -> check(Op,Pair,K,Vs,A) end,D,D)}.
            check(Op,{_,Pid}=Pair,K,Vs,A) ->
                case lists:member(Pair,lookup(K,Pid)) of
                    true -> store(K,A,[V || V <- Vs, keep(V,Op,Pair)]);
                    false -> A
                end.
            lookup(K,Pid) -> [{K,Pid}].
            keep(V,Op,Pair) -> {V,Op}=:=Pair.
            store(K,A,Vs) -> maps:put(K,Vs,A).
            open(Op,{_,Pid}=Pair,K,Vs,A) -> {Op,Pair,lookup(K,Pid),Vs,A}.
            shadow({_,_}=Pair,Rows) -> lists:map(fun(Pair) -> read(Pair) end,Rows).
            read({X,Y}=Pair) -> {Pair,Y,X}.
            mixed({_,_}=Pair,Rows) -> lists:map(fun(_) -> both(Pair) end,Rows).
            direct(V) -> both(V).
            both({X,Y}=Pair) -> {Y,Pair,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "pair_capture_probe.erl"));
        var check = Body("check");
        int field = Array.FindIndex(check, op => Opcode(op) == GetTupleElement);
        int trim = Array.FindIndex(check, op => Opcode(op) == TrimFrame);
        if (check.Any(op => Opcode(op) is IsTuple or TestArity)
            || field < 0 || (string)Property(Items(check[field], "Operands").First(), "Kind") != "x"
            || (string)Property(Items(check[field + 1], "Operands").First(), "Kind") != "x"
            || trim < 5 || !check.Skip(trim - 5).Take(3).Select(op => (int)Value(Items(op, "Operands").First()))
                .SequenceEqual(new[] { 3, 4, 1 })
            || !Body("open").Any(op => Opcode(op) == IsTuple)
            || !Body("read").Any(op => Opcode(op) == IsTuple)
            || !Body("both").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongPairCapture);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongShortResults = "Reuse only dying inputs and keep guarded length and unary call results in X0.";

    private static void VerifyShortResults()
    {
        const string source = """
            -module(short_results_probe).
            -export([swap/2,measure/1,convert/1,cells/2,filter/1,carry/2,preserve/3]).
            swap({_,_}=K,T) -> ets:insert(T,K),T.
            measure(L) when is_list(L) -> length(L);
            measure(I) when is_integer(I) -> I.
            convert(X) -> pack(3,integer_to_list(X div 1000)).
            pack(N,L) -> {N,L}.
            cells(A,B) -> fun(V) -> [A,V,B] end.
            filter(Xs) -> F=fun(skip)->false;(_)->true end, lists:filter(F,Xs).
            carry(Xs,K) -> F=fun(X)-> X=/=K end, lists:filter(F,Xs).
            preserve(A,B,C) -> [B,A,C,C].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "short_results_probe.erl"));
        var length = Body("measure").Single(op => Opcode(op) == GcBifOne);
        var list = Items(length, "Operands").ElementAt(3);
        var conversion = Body("convert");
        if (Value(Items(length, "Operands").Last()) != 0
            || list.GetType().GetProperty("TypeIndex")!.GetValue(list) is not int
            || !conversion.Any(op => Opcode(op) == GcBifTwo && Value(Items(op, "Operands").Last()) == 0)
            || !conversion.Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").Last()) == 1)
            || !Body("filter").Any(op => Opcode(op) == Swap)
            || !Body("swap").Any(op => Opcode(op) == Swap)
            || Body("-cells/2-fun-0-").Any(op => Opcode(op) == Move))
        {
            throw new InvalidOperationException(WrongShortResults);
        }

        object[] Body(string name)
        {
            var function = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(function, "FirstInstructionIndex");
            int end = (int)Property(function, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPreTrimOrder = "Sort loads on the Y slots before compaction and preserve the order of chained relocations.";

    private static void VerifyPreTrimOrder()
    {
        var slots = BeamModuleCompiler.StackSlotsBeforeTrim(3, 4, [(2, 4)]);
        var forwarded = BeamModuleCompiler.StackSlotsBeforeTrim(2, 3, [(0, 1), (1, 4)]);
        var unchanged = BeamModuleCompiler.StackSlotsBeforeTrim(1, 3, []);
        if (!slots.SequenceEqual(new[] { 3, 2, 5, 6 })
            || !forwarded.SequenceEqual(new[] { 2, 3, 0 })
            || !unchanged.SequenceEqual(new[] { 1, 2, 3 }))
        {
            throw new InvalidOperationException(WrongPreTrimOrder);
        }
    }

    private const string WrongRecordTransfers = "Copy the incoming update only for private, unaliased record transfers and keep the original alive on shared edges.";

    private static void VerifyRecordTransfers()
    {
        const string source = """
            -module(record_transfer_probe).
            -export([run/3,open/2,mixed/3,escape/0,alias/2,fresh/3]).
            -record(row,{data,count}).
            run(K,C,S) ->
                R = reduce(K,S#row{count=abs(C)}),
                {S,R}.
            reduce(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
            fresh(K,C,#row{}=S) ->
                consume(K,S#row{count=abs(C)}).
            consume(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
            open(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
            mixed(true,K,S) -> shared(K,S#row{count=abs(K)});
            mixed(false,K,S) -> {S,shared(K,S)}.
            shared(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
            escape() -> fun indirect/2.
            indirect(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V},A) end,D,D)}.
            alias(K,#row{data=D}=S) ->
                S#row{data=maps:fold(fun(Key,V,A) -> maps:put(Key,{K,V,S},A) end,D,D)}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_transfer_probe.erl"));
        var atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();

        string Hint(string name)
        {
            var update = Body(name).Single(item => Opcode(item) == UpdateRecord);

            return atoms[(int)Value(Items(update, "Operands").First())];
        }

        if (Hint("consume") != "inplace" || Hint("fresh") != "copy"
            || Hint("reduce") != "reuse" || Hint("run") != "reuse"
            || Hint("shared") == "inplace" || Hint("open") == "inplace"
            || Hint("alias") == "inplace" || Hint("indirect") == "inplace"
            || !Body("consume").Any(item => Opcode(item) == AllocateHeap && Value(Items(item, "Operands").First()) == 1)
            || !Body("open").Any(item => Opcode(item) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongRecordTransfers);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongComparisonEffects = "Eliminate the invalid boolean path only after a comparison and preserve the predicate over a conditional call.";

    private static void VerifyComparisonEffects()
    {
        const string source = """
            -module(comparison_effect_probe).
            -export([different/1,same/1,unknown/1,again/1,lookup/2,numeric/1]).
            lookup(find,X) ->
                Rows = [{key,X}],
                Flag = false /= lists:keyfind(key,1,Rows),
                Flag orelse erlang:put(X,missing),
                {X,not Flag};
            lookup(_,X) -> {X,skipped}.
            numeric(X) ->
                Flag = 1 == erlang:get(X),
                Flag andalso erlang:put(X,number),
                {Flag,not Flag}.
            different(X) ->
                Flag = absent /= erlang:get(X),
                Flag orelse erlang:put(X,changed),
                {true,not Flag}.
            same(X) ->
                Flag = erlang:get(X) =:= 1,
                Flag andalso erlang:put(X,hit),
                {result,not Flag}.
            unknown(X) ->
                Flag = erlang:get(X),
                Flag orelse erlang:put(X,changed),
                {true,not Flag}.
            again(X) ->
                Flag = absent /= erlang:get(X),
                Flag orelse erlang:put(X,changed),
                {Flag,not Flag}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "comparison_effect_probe.erl"));
        if (!BranchesOnSavedPredicate("different", ExactNotEqualTest)
            || !BranchesOnSavedPredicate("same", ExactEqualTest)
            || !BranchesOnSavedPredicate("again", ExactNotEqualTest)
            || !BranchesOnSavedPredicate("numeric", ExactEqualTest)
            || !BranchesOnSavedPredicate("lookup", ExactNotEqualTest, checksEntry: true)
            || Body("unknown").Count(item => Opcode(item) == ExactEqualTest || Opcode(item) == ExactNotEqualTest) < 2)
        {
            throw new InvalidOperationException(WrongComparisonEffects);
        }

        bool BranchesOnSavedPredicate(string name, int opcode, bool checksEntry = false)
        {
            var body = Body(name);
            var tests = body.Where(item => Opcode(item) == ExactEqualTest || Opcode(item) == ExactNotEqualTest).ToArray();

            if (checksEntry && (tests.Length != 2 || Opcode(tests[0]) != ExactEqualTest
                || (string)Property(Items(tests[0], "Operands").ElementAt(1), "Kind") != "x"
                || Value(Items(tests[0], "Operands").ElementAt(1)) != 0))
            {
                return false;
            }

            return tests.Length == (checksEntry ? 2 : 1) && Opcode(tests[^1]) == opcode
                && (string)Property(Items(tests[^1], "Operands").ElementAt(1), "Kind") == "y"
                && body.Count(item => Opcode(item) == BifTwo) == 2;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConsDelivery = "Allocate before splitting a dying cons and only annotate an atom proven on every incoming edge.";

    private static void VerifyConsDelivery()
    {
        const string source = """
            -module(cons_delivery_probe).
            -export([run/2,open/3,keep/2,shadow/2]).
            run(left,Rows) -> collect(add,Rows);
            run(right,Rows) -> collect(remove,Rows).
            collect(Op,Rows) ->
                lists:map(fun(Items) -> accepted(Items,Op) end,Rows).
            accepted(Items,Op) -> [Item || Item <- Items, deliver(Item,Op,data)].
            deliver([Pid|Rest],Op,Data) ->
                Pid ! {Rest,Op,Data},
                true;
            deliver({_,_}=Pair,add,Data) ->
                erlang:put(Pair,[Data]),
                false.
            open([Pid|Rest],Op,Data) ->
                Pid ! {Rest,Op,Data},
                true;
            open({_,_}=Pair,add,Data) ->
                erlang:put(Pair,[Data]),
                false.
            keep([Pid|Rest]=All,Msg) -> Pid ! {All,Rest,Msg}, true.
            shadow(Op,Items) -> {Op,[K || {K,Op} <- Items, open(K,Op,item)]}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cons_delivery_probe.erl"));
        if (!Check("deliver", typed: true) || !Check("open", typed: false))
        {
            throw new InvalidOperationException(WrongConsDelivery);
        }

        bool Check(string name, bool typed)
        {
            var ops = Body(name);
            int split = Array.FindIndex(ops, item => Opcode(item) == GetList);
            int tuple = Array.FindIndex(ops, item => Opcode(item) == TestArity);
            if (split <= 0 || Opcode(ops[split - 1]) != AllocateHeap
                || Value(Items(ops[split - 1], "Operands").Last()) != 3
                || Value(Items(ops[split], "Operands").Last()) != 0
                || tuple < 0 || Opcode(ops[tuple + 1]) != ExactEqualTest)
            {
                return false;
            }

            var operand = Items(ops[tuple + 1], "Operands").ElementAt(1);

            return (operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is int) == typed;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackPipeline = "Keep the callback and accumulator across both calls, and test the pair on open entries.";

    private static void VerifyCallbackPipeline()
    {
        const string source = """
            -module(fold_inputs_probe).
            -export([run/3,open/3]).
            run(Op,{K,V},A) -> closed(Op,{K,V},A).
            closed(go,{K,V},A) ->
                Input = [{a,{b,K},{c,V}}],
                lists:foldl(fun combine/2,A,[T || T <- lists:reverse(Input), is_tuple(T)]);
            closed(stop,_,A) -> A.
            open(go,{K,V},A) ->
                Input = [{a,{b,K},{c,V}}],
                lists:foldl(fun combine/2,A,[T || T <- lists:reverse(Input), is_tuple(T)]);
            open(stop,_,A) -> A.
            combine(T,A) -> [T|A].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "fold_inputs_probe.erl"));
        if (!Check("closed", checkPair: false) || !Check("open", checkPair: true))
        {
            throw new InvalidOperationException(WrongCallbackPipeline);
        }

        bool Check(string name, bool checkPair)
        {
            var ops = Body(name);
            int allocation = Array.FindIndex(ops, op => Opcode(op) == AllocateHeap);
            int make = Array.FindIndex(ops, op => Opcode(op) == MakeFun);
            int select = Array.FindIndex(ops, op => Opcode(op) == SelectValue);
            int test = Array.FindIndex(ops, op => Opcode(op) == TestArity);

            return select >= 0 && allocation > select && make > allocation
                && Value(Items(ops[allocation], "Operands").First()) == 2
                && Value(Items(ops[allocation], "Operands").Last()) == 3
                && !ops.Any(op => Opcode(op) == TestHeap)
                && (checkPair ? test > select && test < allocation : test < 0);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFoldCleanup = "Release the callback argument before cleanup and retain reason and stack on the exceptional edge.";

    private static void VerifyFoldCleanup()
    {
        const string source = """
            -module(cleanup_fold_probe).
            -export([run/2]).
            -record(bag,{items,seen}).
            run(K,#bag{items=Items}=S) ->
                Rows=fetch(rows,K),
                A=prepare(K,S#bag{items=lists:delete(K,Items)}),
                try
                    lists:foldl(fun(Row,Bag) -> process_row(Row,Bag) end,A,Rows)
                after
                    erlang:put(cleanup,{done,K})
                end.
            fetch(rows,K) -> erlang:get(K).
            prepare(K,#bag{}=S) -> erlang:put(prepared,K),S.
            process_row(fail,_) -> erlang:error(row_failure);
            process_row(X,#bag{seen=Old}=S) -> S#bag{seen=[X|Old]}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "cleanup_fold_probe.erl"));
        var ops = Body("run");
        int allocation = Array.FindIndex(ops, op => Opcode(op) == Allocate);
        int callback = Array.FindIndex(ops, op => Opcode(op) == MakeFun);
        int enter = Array.FindIndex(ops, op => Opcode(op) == TryEnter);
        int handler = Array.FindIndex(ops, op => Opcode(op) == TryCase);
        int raise = Array.FindIndex(ops, op => Opcode(op) == Raise);
        if (allocation < 0 || Value(Items(ops[allocation], "Operands").First()) != 3
            || callback <= allocation || enter <= callback || handler <= enter || raise <= handler
            || !ops.Take(handler).Any(op => Trims(op, 2, 1))
            || !ops.Skip(handler).Any(op => Trims(op, 1, 2))
            || !Items(ops[raise], "Operands").All(op => (string)Property(op, "Kind") == "y"))
        {
            throw new InvalidOperationException(WrongFoldCleanup);
        }

        static bool Trims(object op, int drop, int keep) => Opcode(op) == TrimFrame
            && Value(Items(op, "Operands").First()) == drop
            && Value(Items(op, "Operands").Last()) == keep;

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReplyFrame = "Check the request before allocating each reply frame and preserve failures for unproven results.";

    private static void VerifyPartitionedReplies()
    {
        const string source = """
            -module(request_rows_probe).
            -export([process/3,transition/2,inspect/1,dispatch/3,prepare/3,pair/2]).
            -record(box,{id,tag}).
            process({take,Key},{Id,_},S) ->
                R={Key,Id},
                {ok,done,try dispatch(take,R,S) after erlang:put(cleaned,R) end};
            process({peek,Key},{Id,_}=Who,S) ->
                Next=transition(Id,S),
                case inspect(Key) of
                    [_|_]=Values -> {ok,Values,Next};
                    [] -> {later,dispatch(Key,Who,Next)}
                end;
            process({listen,Key,Rest},{Id,_},S) ->
                {ok,inspect(Key),dispatch(Key,[Id|Rest],transition(Id,S))};
            process({store,Flag,Key},{Id,_},S) ->
                R={Key,Id},
                Next=prepare(Flag,R,S),
                {Result,New}=pair(Flag,R),
                {ok,Result,dispatch(store,New andalso R,if New -> transition(Id,Next); true -> Next end)};
            process(read,_,S) -> {ok,S,S};
            process(size,_,#box{id=I}=S) -> {ok,inspect(I),S};
            process(_,_,S) -> {ok,unknown,S}.
            transition(Id,S) -> {Id,S}.
            inspect(X) -> X.
            dispatch(take,_,fail) -> error(failed);
            dispatch(Tag,Arg,S) -> {Tag,Arg,S}.
            prepare(Flag,R,S) -> {Flag,R,S}.
            pair(Flag,R) -> {R,Flag}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "request_rows_probe.erl"));
        var ops = Body("process");
        int select = Array.FindIndex(ops, op => Opcode(op) == SelectTupleArity);
        int frame = Array.FindIndex(ops, op => Opcode(op) is Allocate or AllocateHeap);
        if (select < 0 || frame <= select || ops.Count(op => Opcode(op) == SelectValue) != 4
            || !ops.Where(op => Opcode(op) is Allocate or AllocateHeap)
                .Select(op => Value(Items(op, "Operands").First())).SequenceEqual([4, 4, 3, 3, 1])
            || ops.Count(op => Opcode(op) == CaseEnd) != 1 || ops.Count(op => Opcode(op) == TryCase) != 1)
        {
            throw new InvalidOperationException(WrongReplyFrame);
        }

        string uncertain = source.Replace("pair(Flag,R) -> {R,Flag}.", "pair(Flag,R) -> external:pair(Flag,R).", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(uncertain, "request_rows_probe.erl"));
        if (!Body("process").Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongReplyFrame);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSavedInput = "Prefer a live argument copy until overwritten and keep a closed catch separate from a shared tail.";

    private static void VerifySavedInputs()
    {
        const string source = """
            -module(saved_inputs_probe).
            -export([put_count/1,feed/5,route/2,mutate/2,measure/1,collect/4]).
            put_count(Key) ->
                case catch ets:update_counter(saved_counts, Key, 1) of
                    {'EXIT', {badarg, _}} -> ets:insert(saved_counts, {Key, 1});
                    Old -> Old
                end.
            feed(A,B,C,D,E) ->
                N=measure(erlang:iolist_size(B)+E),
                V=route(C,D),
                collect(A,V,B,N).
            measure(X) -> X+1.
            route(X,Y) -> {X,Y}.
            collect(A,B,C,D) -> {A,B,C,D}.
            mutate(A,B) ->
                V=route(B,A),
                collect(V,A,B,A).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "saved_inputs_probe.erl"));
        var count = Body("put_count");
        var feed = Body("feed");
        int close = Array.FindIndex(count, op => Opcode(op) == CatchEnd);
        if (close < 0 || !count.Take(close).Any(op => Copy(op, 0, 1))
            || !count.Take(close).Any(op => Opcode(op) == ExternalCall)
            || !count.Skip(close).Any(op => Opcode(op) == TailExternalCallWithFrame)
            || !count.Skip(close).Any(op => Opcode(op) == Deallocate)
            || !feed.TakeWhile(op => Opcode(op) != ExternalCall).Any(op => Copy(op, 1, 0)))
        {
            throw new InvalidOperationException(WrongSavedInput);
        }

        static bool Copy(object op, int from, int to) => Opcode(op) == Move
            && Items(op, "Operands").All(arg => (string)Property(arg, "Kind") == "x")
            && Value(Items(op, "Operands").First()) == from
            && Value(Items(op, "Operands").Last()) == to;

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTupleHome = "Use the final argument for nested tuples only after its last independent field read.";

    private static void VerifyOutgoingTuples()
    {
        const string source = """
            -module(tail_fields_probe).
            -export([submit/4,listen/3,repeat/3,build/5,store/2,collect/5]).
            -record(args,{a,b,c}).
            -record(pair,{x,y,z}).
            submit(P,A,B,C) -> store(P,{new,#args{a=A,b=B,c=C}}).
            listen(P,A,B) when is_atom(A) -> store(P,{on,{name,A},B}).
            repeat(P,A,B) -> store(P,{on,{name,A},B,A}).
            build(A,B,C,D,E) -> S=#pair{x=E,y=D,z=sets:new()}, collect(A,B,C,S,[]).
            store(P,T) -> {P,T}.
            collect(A,B,C,D,E) -> {A,B,C,D,E}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tail_fields_probe.erl"));
        if (!Homes("submit").SequenceEqual([1, 1])
            || !Homes("listen").SequenceEqual([1, 1])
            || !Homes("repeat").SequenceEqual([3, 1])
            || !Homes("build").SequenceEqual([3]))
        {
            throw new InvalidOperationException(WrongTupleHome);
        }

        IEnumerable<BigInteger> Homes(string name) => Body(name)
            .Where(op => Opcode(op) == PutTuple)
            .Select(op => Value(Items(op, "Operands").First()));

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFieldPlan = "Test carriers before destructive projection and retain the original operand for each failure.";

    private static void VerifyProjectedFieldPlans()
    {
        const string source = """
            -module(field_plans_probe).
            -export([send/2,pack/3,convert/2]).
            -record(cfg,{addr,spare,cb,params,version,auth}).
            -record(addr,{id,remote}).
            -record(data,{version,id,body}).
            -record(packet,{auth,data}).
            -record(result,{key,flags,body,tail,extra}).
            send(#cfg{version=V,cb=M,params=Args},Msg) ->
                catch M:sublist(Args,V,Msg).
            pack(#cfg{addr=A,auth=H},V,B) ->
                I=A#addr.id,
                D=#data{version=V,id=I,body=B},
                #packet{auth=H,data=D}.
            convert(#cfg{version=V},T) when is_integer(V), V>=4 ->
                #result{key=K,flags=F,body=B,tail=L,extra=E}=T,
                {value,K,F,B,L,E};
            convert(_,T) ->
                #result{key=K,flags=F,body=B}=T,
                {value,K,F,B}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "field_plans_probe.erl"));
        var call = Body("send");
        int frame = Array.FindIndex(call, op => Opcode(op) == Allocate);
        var pack = Body("pack");
        var convert = Body("convert");
        if (frame < 0 || Value(Items(call[frame], "Operands").First()) != 1
            || call.Take(frame).Count(op => Opcode(op) == GetTupleElement) != 3
            || call.Count(op => Opcode(op) == Swap) != 3
            || !pack.Any(op => Opcode(op) == BadRecord && Value(Items(op, "Operands").First()) == 3)
            || pack.Any(op => Opcode(op) == Move)
            || convert.Count(op => Opcode(op) == BadMatch && Value(Items(op, "Operands").First()) == 1) != 2
            || convert.Any(op => Opcode(op) == Jump))
        {
            throw new InvalidOperationException(WrongFieldPlan);
        }

        const string result = "#packet{auth=H,data=D}.";
        string named = source.Replace(result, "Out=#packet{auth=H,data=D}, Out.", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(named, "field_plans_probe.erl"));
        if (Body("pack").Any(op => Opcode(op) == Move))
        {
            throw new InvalidOperationException(WrongFieldPlan);
        }

        string rebound = source.Replace(result, "B=#packet{auth=H,data=D}, B.", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(rebound, "field_plans_probe.erl"));
        if (!Body("pack").Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongFieldPlan);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSelectedPath = "The selector and each failing record access must retain their own inputs.";

    private static void VerifySelectedPath()
    {
        const string source = """
            -module(selected_path).
            -export([resolve/2,split/1,locate/3,open/2,get_state/1,save/2]).
            -record(box,{base,dirs,unused}).
            resolve(Input,S) ->
                Parts=?MODULE:split(Input),
                Name=lists:last(Parts),
                Full=case Parts of
                    ["!",_|_] -> Input;
                    ["prefix",Tail] -> filename:join(S#box.base,Tail);
                    _ -> filename:join(S#box.base,Input)
                end,
                Path=?MODULE:locate(S#box.dirs,Name,Full),
                case ?MODULE:open(Path,[read]) of
                    {found,Value} ->
                        Prev=?MODULE:get_state(S),
                        Next=?MODULE:save([{list_to_binary([]),Path,Value}|Prev],S),
                        {result,{parts,[]},Next};
                    _Missing -> {result,missing,S}
                end.
            split("one") -> ["!","x"];
            split("two") -> ["prefix","tail"];
            split(X) -> [X].
            locate(D,N,F) -> {D,N,F}.
            open({_, "missing", _},_) -> error;
            open(_,_) -> {found,good}.
            get_state(_) -> [].
            save(X,S) -> {X,S}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "selected_path.erl"));
        if (Body("resolve").Count(op => Opcode(op) == SelectValue) != 1
            || Body("resolve").Count(op => Opcode(op) == BadRecord) != 3
            || !Body("resolve").Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 4))
        {
            throw new InvalidOperationException(WrongSelectedPath);
        }

        var ignored = source.Replace("    case ?MODULE:open", "    ignored, case ?MODULE:open", StringComparison.Ordinal)
            .Replace("_Missing ->", "_Missing -> unused,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(ignored, "selected_path.erl"));
        if (Body("resolve").Count(op => Opcode(op) == SelectValue) != 1)
        {
            throw new InvalidOperationException(WrongSelectedPath);
        }

        var duplicate = source.Replace("prefix", "!refix", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(duplicate, "selected_path.erl"));
        if (Body("resolve").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongSelectedPath);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMonitoredReturn = "Use a receive marker only when every accepted message matches the fresh monitor reference.";

    private static void VerifyMonitoredReturn()
    {
        const string source = """
            -module(monitored_return).
            -export([deliver/3]).
            deliver(A,B,here = C) -> make(A,B,C);
            deliver(A,B,C) ->
                {_, Ref} = spawn_monitor(fun() -> exit(make(A,B,C)) end),
                receive {'DOWN',Ref,process,_,Value} -> Value end.
            make(X,Y,Z) -> {X,Y,Z}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "monitored_return.erl"));
        var receive = Body("deliver");
        var operations = receive.Select(Opcode).Where(op =>
            op is ReceiveMarkerReserve or ReceiveMarkerBind or ReceiveMarkerUse or LoopReceive or ReceiveMarkerClear or RemoveMessage);
        if (!operations.SequenceEqual([ReceiveMarkerReserve, ReceiveMarkerBind, ReceiveMarkerUse, LoopReceive, ReceiveMarkerClear, RemoveMessage])
            || receive.Any(i => Opcode(i) == BadMatch))
        {
            throw new InvalidOperationException(WrongMonitoredReturn);
        }

        var open = source.Replace("Value end.", "Value; other -> skipped end.", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(open, "monitored_return.erl"));
        if (Body("deliver").Any(i => Opcode(i) == ReceiveMarkerUse))
        {
            throw new InvalidOperationException(WrongMonitoredReturn);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSpawnWait = "Hold only live inputs across selective receive and group declared closures before construction.";

    private static void VerifySpawnWait()
    {
        const string source = """
            -module(spawn_wait).
            -export([run/4,init/1,open/1,fetch/1,apply_one/2]).
            run(A,B,C,initial) ->
                S=self(),
                spawn(fun() -> init(S) end),
                receive {ready,Key} -> ok end,
                run(A,B,C,Key);
            run(_,stop,_,Key) ->
                finish(Key),
                ok;
            run(_,Action,_,Key) ->
                {ok,Value}=spawn_wait:apply_one(Key,Action),
                Value.
            init(Owner) ->
                process_flag(trap_exit,true),
                Opts=[{enabled,true},{add,{name,first},fun first/1},
                      {add,{name,second},fun second/1},{max,3}],
                {ok,State}=spawn_wait:open(Opts),
                Token=spawn_wait:fetch(State),
                Owner ! {ready,Token},
                receive {finish,State,closed} -> ok end.
            first(X) -> {first,X}.
            second(X) -> {second,X}.
            open([{enabled,true},{add,{name,first},A},{add,{name,second},B},{max,3}]) ->
                {ok,{A(a),B(b)}}.
            fetch(State) -> {self(),State}.
            finish({Pid,State}) -> Pid ! {finish,State,closed}.
            apply_one(_,bad) -> invalid;
            apply_one({Pid,State},go) -> Pid ! {finish,State,closed},{ok,State}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "spawn_wait.erl"));
        var run = Body("run");
        var init = Body("init");
        int remove = Array.FindIndex(run, i => Opcode(i) == RemoveMessage);
        if (remove < 0 || Opcode(run[remove + 1]) != GetTupleElement
            || !run.Any(i => Opcode(i) == AllocateHeap)
            || !run.Any(i => Opcode(i) == BadMatch)
            || !init.Zip(init.Skip(1)).Any(pair => Opcode(pair.First) == MakeFun && Opcode(pair.Second) == MakeFun)
            || !init.Any(i => Opcode(i) == LoopReceiveEnd))
        {
            throw new InvalidOperationException(WrongSpawnWait);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRoutedFields = "Verify callback arity and tuple choices on every incoming edge before dispatching record updates.";

    private static void VerifyRoutedFields()
    {
        const string source = """
            -module(routed_fields).
            -record(row,{left,right,kind,data}).
            -export([apply_row/1,alternate/1,decorate/2,read/1,id/1]).
            apply_row(R) ->
                F=fun({M,N},V)->routed_fields:id({M,N,V}) end,
                forward(R,F).
            alternate(R) ->
                F=fun({M,N},V)->routed_fields:id({V,N,M}) end,
                forward(R,F).
            forward(R,F) ->
                choose(R,R#row.left,R#row.right,F).
            choose(#row{kind=a}=R,L,H,F) ->
                D=R#row.data,
                K=routed_fields:read(D),
                case lists:keysearch(alpha,1,D) of
                    {value,{_,{_,_}=P}} ->
                        {yes,R#row{kind=routed_fields:decorate(a,K),
                                   left=F(P,L),
                                   right=F(K,H)}};
                    {value,{_,_}} ->
                        {yes,R#row{kind=routed_fields:decorate(a,K),
                                   left=F(K,L),
                                   right=F(K,H)}}
                end;
            choose(#row{kind=b}=R,L,H,F) ->
                D=R#row.data,
                K=routed_fields:read(D),
                case lists:keysearch(beta,1,D) of
                    {value,{_,{_,_}=P}} ->
                        {yes,R#row{kind=routed_fields:decorate(b,K),
                                   left=F(K,L),
                                   right=F(P,H)}};
                    {value,{_,_}} ->
                        {yes,R#row{kind=routed_fields:decorate(b,K),
                                   left=F(K,L),
                                   right=F(K,H)}}
                end;
            choose(#row{kind=c}=R,L,H,F) ->
                D=R#row.data,
                {value,{_,{_,_}=P}}=lists:keysearch(gamma,1,D),
                case routed_fields:read(D) of
                    {_,_}=K ->
                        {yes,R#row{kind=routed_fields:decorate(c,K),
                                   left=F(P,L),
                                   right=F(K,H)}};
                    none ->
                        {yes,R#row{kind="unknown",
                                   left=F(P,L),
                                   right=F(P,H)}}
                end;
            choose(_,_,_,_) -> no.
            decorate(T,K) -> {T,K}.
            read(D) -> proplists:get_value(key,D,none).
            id(V) -> V.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "routed_fields.erl"));
        var choose = Body("choose");
        if (choose.Count(i => Opcode(i) == SelectValue) != 1
            || choose.Count(i => Opcode(i) == CallFunTyped) != 12
            || choose.Count(i => Opcode(i) == UpdateRecord) != 6
            || choose.Count(i => Opcode(i) == BadMatch) != 1
            || choose.Count(i => Opcode(i) == CaseEnd) != 3)
        {
            throw new InvalidOperationException(WrongRoutedFields);
        }

        var checkedSource = source.Replace(
            "choose(R,R#row.left,R#row.right,F).",
            "{A,B}=pair(R#row.left,R#row.right), choose(R,A,B,F).")
            + "\npair(A,B) -> {A,B}.\n";
        code = Code(CodeGeneration.CompileBeamModule(checkedSource, "routed_fields.erl"));
        if (Body("choose").Count(i => Opcode(i) == CallFunTyped) != 12)
        {
            throw new InvalidOperationException(WrongRoutedFields);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("apply_row/1,", "choose/4,apply_row/1,"), "routed_fields.erl"));
        if (Body("choose").Any(i => Opcode(i) == CallFunTyped))
        {
            throw new InvalidOperationException(WrongRoutedFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRowStack = "Share the stack head match and retire branch temporaries before the common record continuation.";

    private static void VerifyRowStack()
    {
        const string source = """
            -module(row_stack).
            -record(row,{key,kind,items}).
            -export([fold/3,deliver/2]).
            fold(#row{kind=T,key=K}=R,Acc,_Sink) when T==done;T==open ->
                dict:update(K,fun(Old)->[R|Old] end,[R],Acc);
            fold(#row{kind=start,key=K,items=L}=R,Acc,Sink) ->
                Mark=read(L),
                {Value,Next}=case dict:find(K,Acc) of
                    {ok,[#row{kind=done}=D,#row{kind=open}=O|Tail]} ->
                        OL=O#row.items,
                        C=read(OL),
                        U=O#row{items=OL++[{after_key,Mark}]},
                        DL=D#row.items,
                        V=D#row{items=DL++[{before_key,C}]},
                        row_stack:deliver(Sink,U),
                        row_stack:deliver(Sink,V),
                        {C,dict:store(K,Tail,Acc)};
                    {ok,[#row{kind=open}=O|Tail]} ->
                        OL=O#row.items,
                        C=read(OL),
                        U=O#row{items=OL++[{after_key,Mark}]},
                        row_stack:deliver(Sink,U),
                        {C,dict:store(K,Tail,Acc)};
                    {ok,[#row{kind=done}=D|Tail]} ->
                        C=fallback(L),
                        DL=D#row.items,
                        V=D#row{items=DL++[{before_key,C}]},
                        row_stack:deliver(Sink,V),
                        {C,dict:store(K,Tail,Acc)};
                    _ -> {absent,Acc}
                end,
                A=R#row{items=L++[{result,Value}]},
                row_stack:deliver(Sink,A),
                Next;
            fold(_,Acc,_) -> Acc.
            read(L) -> proplists:get_value(key,L).
            fallback(L) -> proplists:get_value(fallback,L).
            deliver(Pid,Item) -> Pid ! Item.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "row_stack.erl"));
        var fold = Body("fold");
        if (fold.Count(i => Opcode(i) == SelectValue) != 2
            || fold.Count(i => Opcode(i) == GetList) != 2
            || fold.Count(i => Opcode(i) == UpdateRecord) != 5
            || fold.Count(i => Opcode(i) == TrimFrame) != 2
            || !fold.Any(i => Opcode(i) == MakeFun))
        {
            throw new InvalidOperationException(WrongRowStack);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFieldKeys = "Combine only constant pattern fields and keep the matched tuple available for fallback.";

    private static void VerifyFieldKeys()
    {
        const string source = """
            -module(field_keys).
            -record(option,{id,mode=off,data}).
            -record(packet,{key,body}).
            -export([make/1,find/1,decode/1,variable/1]).
            make(absent) -> absent;
            make(X) when is_binary(X) -> #option{id={1,2,3},data=X}.
            find(missing) -> absent;
            find([]) -> absent;
            find([#option{id={1,2,3},data=V}|_]) -> V;
            find([_|T]) -> find(T).
            decode(#packet{key={4,5,6},body=B}) ->
                {yes,lists:duplicate(2,B)};
            decode(#packet{key=K}) -> {no,{unknown,K}}.
            variable(#packet{key={N,N,6}}) -> N;
            variable(_) -> missing.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "field_keys.erl"));
        var find = Body("find");
        var decode = Body("decode");
        if (Body("make").Any(i => Opcode(i) == Allocate)
            || find.Count(i => Opcode(i) == GetList) != 1 || find.Any(i => Opcode(i) == TestArity)
            || decode.Any(i => Opcode(i) == TestArity)
            || !decode.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 0)
            || !Body("variable").Any(i => Opcode(i) == TestArity))
        {
            throw new InvalidOperationException(WrongFieldKeys);
        }

        const string projected = """
            -module(project_fields).
            -record(box,{value}).
            -record(inner,{left,right}).
            -record(key,{a,b}).
            -export([extract/1,compare/2,relay/1]).
            extract(#box{value=B}) ->
                I=B#box.value,
                Flag=I#inner.left#box.value,
                V=I#inner.right,
                case {V,Flag} of
                    {#key{},on} -> V;
                    {_,_} -> {V,Flag}
                end.
            compare(#inner{}=I,A) -> check(I,A).
            check(I,A) ->
                #inner{left=L,right=R}=I,
                B=project_fields:relay(R),
                case {A,B} of
                    {none,_} -> {ok,L,[]};
                    {A,none} when is_binary(A) -> {ok,L,[missing]};
                    {A,A} -> {ok,L,[]};
                    _ -> {error,different}
                end.
            relay(V) -> V.
            """;
        code = Code(CodeGeneration.CompileBeamModule(projected, "project_fields.erl"));
        var extract = Body("extract");
        var check = Body("check");
        if (extract.Any(i => Opcode(i) is Allocate or CaseEnd) || extract.Count(i => Opcode(i) == BadRecord) != 3
            || extract.Count(i => Opcode(i) == PutTuple) != 1
            || check.Any(i => Opcode(i) == TestArity) || check.Count(i => Opcode(i) == PutTuple) != 2)
        {
            throw new InvalidOperationException(WrongFieldKeys);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedOutputs = "Rebuild only changed tag layers and remove redundant alternatives only for closed input sets.";

    private static void VerifyTaggedOutputs()
    {
        const string source = """
            -module(tagged_outputs).
            -export([box/2,low/2,high/2,open/3,inspect/1,emit/2]).
            box({a,_},Details) -> {ok,Details};
            box({c,R},_) -> {failed,{item,{other,R}}};
            box({b,R},_) -> {failed,{item,{b,R}}}.
            low(N,K) -> check(N,K,low).
            high(N,K) -> check(N,K,high).
            check(N,K,low) when K =< N -> ok;
            check(N,K,high) when N =< K -> ok;
            check(_,_,_) -> {error,range}.
            open(N,K,low) when K =< N -> ok;
            open(N,K,high) when N =< K -> ok;
            open(_,_,_) -> {error,range}.
            -record(whole,{a,b}).
            -record(meta,{a,b,c}).
            -record(part,{v}).
            inspect(X) -> encode(make(X)).
            make({#whole{}=T,skip}) -> T;
            make({A,B}) -> {A,B}.
            encode(Key=#whole{}) -> tagged_outputs:emit(main,Key);
            encode({I,#meta{}}) when is_integer(I) -> tagged_outputs:emit(int,I);
            encode({#part{v=V},_}) -> V.
            emit(K,V) -> {K,V}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "tagged_outputs.erl"));
        var box = Body("box");
        var check = Body("check");
        var open = Body("open");
        var encode = Body("encode");
        if (box.Count(i => Opcode(i) == SelectValue) != 1 || box.Count(i => Opcode(i) == PutTuple) != 6
            || check.Count(i => Opcode(i) == ExactEqualTest) != 1
            || !open.Any(i => Opcode(i) == SelectValue || Opcode(i) == ExactEqualTest)
            || !encode.Any(i => Opcode(i) == SelectTupleArity) || encode.Any(i => Opcode(i) == IsTuple))
        {
            throw new InvalidOperationException(WrongTaggedOutputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordPath = "Project checked call and record fields at their last independent use and preserve error terms.";

    private static void VerifyRecordPath()
    {
        const string source = """
            -module(record_path).
            -record(r,{data,value}).
            -record(s,{a,b}).
            -export([route/3,run/4,find/1,inspect/1,parts/1,test/4,items/1,pick/2]).
            route(Full=#r{value=V},A,B) ->
                case record_path:inspect(V) of
                    yes -> next(Full,V,A,B);
                    _ -> denied
                end.
            next(R,V,A,B) -> {R,V,B,A}.
            run(X,Y,Z,#r{value=V}) ->
                {P,_}=record_path:parts(Z),
                case record_path:test(
                       X,P,Y,
                       convert(V)) of
                    true -> good;
                    false -> {error,invalid}
                end.
            convert(X) -> erlang:term_to_binary(X).
            find(R) ->
                S=R#r.value,
                Values=S#s.b,
                Items=record_path:items(Values),
                case record_path:pick({k,1},Items) of
                    absent -> false;
                    #r{value=L} -> lists:member({m,2},L)
                end.
            inspect(V) -> V.
            parts(V) -> V.
            test(ok,P,P,_) -> true;
            test(ok,_,_,_) -> false;
            test(_,_,_,_) -> other.
            items(V) -> V.
            pick(_,V) -> V.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "record_path.erl"));
        var route = Body("route");
        var run = Body("run");
        var find = Body("find");
        if (route.Any(i => Opcode(i) == GetTupleElement && Value(Items(i, "Operands").Last()) != 0)
            || !find.Any(i => Opcode(i) == IsTuple) || find.Count(i => Opcode(i) == BadRecord) != 2
            || !run.Any(i => Opcode(i) == BadMatch) || !run.Any(i => Opcode(i) == CaseEnd)
            || Array.FindLastIndex(run, i => Opcode(i) == GetTupleElement) <= Array.FindIndex(run, i => Opcode(i) == LocalCall))
        {
            throw new InvalidOperationException(WrongRecordPath);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFunPaths = "Allocate sibling closures together and delay the projection only for a proven record capture.";

    private static void VerifyFunPaths()
    {
        const string source = """
            -module(fun_paths).
            -record(r,{data,other}).
            -export([start/4,initial/2,join/2]).
            start(#r{}=R,X,Y,F) -> choose(R,X,Y,F).
            choose(R,X,Y,F) ->
                A=fun() -> X == Y end,
                B=fun() ->
                    fun_paths:initial(X,Y) andalso
                        accepted(X) andalso
                        fun_paths:join(R#r.data,
                                       normalize(Y))
                  end,
                C=fun() -> F(R) end,
                case lists:any(fun(E)->E() end,[A,B,C]) of
                    true -> true;
                    false -> no
                end.
            initial({V,_},_) -> V;
            initial(_,_) -> false.
            accepted(X) -> lists:member(X,[{true,yes}]).
            normalize(X) -> erlang:term_to_binary(X).
            join(V,_) -> V.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "fun_paths.erl"));
        var choose = Body("choose");
        var callback = Body("-choose/4-fun-1-");
        if (choose.Count(i => Opcode(i) == MakeFun) != 4 || choose.Any(i => Opcode(i) == TestHeap)
            || !choose.Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 0)
            || callback.Any(i => Opcode(i) == BadRecord) || !callback.Any(i => Opcode(i) == SelectValue)
            || !callback.Any(i => Opcode(i) == TrimFrame))
        {
            throw new InvalidOperationException(WrongFunPaths);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("start/4,", "choose/4,start/4,"), "fun_paths.erl"));
        if (!Body("-choose/4-fun-1-").Any(i => Opcode(i) == BadRecord))
        {
            throw new InvalidOperationException(WrongFunPaths);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScanChoices = "Retain the list tail through maybe and delay the shared record projection until the tag is known.";

    private static void VerifyScanChoices()
    {
        const string source = """
            -module(scan_choices).
            -record(box,{data,name}).
            -export([matches/2,scan/7,prepare/2,wrap/2,check/1,finish/4]).
            matches({by_name,N},#box{name=V}) ->
                scan_choices:prepare(name,N)==project(V);
            matches({by_key,K},#box{name=V}) ->
                equals(K,scan_choices:wrap(key,convert(V))).
            project(V) -> term_to_binary(V).
            convert(V) -> term_to_binary(V).
            equals(A,B) -> scan_choices:prepare(equal,{A,B}).
            prepare(name,N) -> term_to_binary(N);
            prepare(equal,{A,B}) -> A == B.
            wrap(key,V) -> V.
            scan(_A,_B,_C,[],_D,_E,_F) -> {error,not_found};
            scan(A,B,C,[H|T],D,E,F) ->
                maybe
                    true ?= matches(D,H),
                    true ?= allowed(H,E,F),
                    ok ?= finish_one(A,C,B,H)
                else
                    _ -> scan(A,B,C,T,D,E,F)
                end.
            allowed(#box{data=Data},_,_) ->
                case scan_choices:check(Data) of
                    yes -> true;
                    _ -> denied
                end.
            check(V) -> V.
            finish_one(A,C,B,H) ->
                case scan_choices:finish(A,C,B,H) of
                    true -> ok;
                    false -> {error,no}
                end.
            finish(A,C,B,H) -> self() ! {A,C,B,H}, A==accept.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "scan_choices.erl"));
        var matches = Body("matches");
        var scan = Body("scan");
        if (!matches.Any(i => Opcode(i) == SelectValue)
            || matches.Count(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 1) != 2
            || !scan.Any(i => Opcode(i) == TailLocalCallWithFrame)
            || !scan.Any(i => Opcode(i) == GetList && Value(Items(i, "Operands").Last()) == 0))
        {
            throw new InvalidOperationException(WrongScanChoices);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedFlow = "Preserve the nested match and record failure edges and release dead arguments before the second test.";

    private static void VerifyCheckedFlow()
    {
        const string source = """
            -module(checked_flow).
            -export([run/5,prepare/2,send/7]).
            -record(packet,{payload,kind,signature,unused}).
            -record(data,{unused,code,stamp,pad,extra}).
            -record(kind,{id,extra}).
            run(#packet{payload=P,kind=K,signature=S},Choices,Nonce,Issuer,F) ->
                #data{code=Code,stamp=Stamp}=P,
                maybe
                    ok ?= fresh(Stamp),
                    ok ?= verify(
                            checked_flow:prepare(payload,P),
                            K#kind.id,S,Choices,Code,Issuer,F),
                    finish(P,Nonce)
                else
                    {error,Reason} -> {error,Reason}
                end.
            fresh(positive) -> ok;
            fresh(_) -> {error,stale}.
            verify(A,B,C,D,E,F,G) ->
                case checked_flow:send(A,B,C,D,E,F,G) of
                    true -> ok;
                    _ -> {error,rejected}
                end.
            send(A,B,C,D,E,F,G) -> self() ! {A,B,C,D,E,F,G}, G.
            prepare(payload,P) -> self() ! prepared, P.
            finish(P,Nonce) -> {P,Nonce}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "checked_flow.erl"));
        var run = Body("run");
        if (!run.Any(i => Opcode(i) == BadRecord && Value(Items(i, "Operands").Single()) == 1)
            || !run.Any(i => Opcode(i) == BadMatch && Value(Items(i, "Operands").Single()) == 5)
            || !run.Any(i => Opcode(i) == TailLocalCallWithFrame)
            || run.Count(i => Opcode(i) == ExactEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongCheckedFlow);
        }

        // Two failure literals cannot be collapsed to a single constant.
        var open = source.Replace("fresh(positive) -> ok;", "fresh(positive) -> ok; fresh(other) -> {error,other};");
        code = Code(CodeGeneration.CompileBeamModule(open, "checked_flow.erl"));
        if (Body("run").Any(i => Opcode(i) == BadMatch && Value(Items(i, "Operands").Single()) == 5)
            && Body("run").Count(i => Opcode(i) == ExactEqualTest) == 2
            && Body("run").Any(i => Opcode(i) == TailLocalCallWithFrame))
        {
            throw new InvalidOperationException(WrongCheckedFlow);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongEventText = "Dispatch disjoint tuple arities before destructuring list arguments and allocating the call frame.";

    private static void VerifyEventText()
    {
        const string source = """
            -module(event_text).
            -record(entry,{a,b,c,d,e}).
            -export([render/3]).
            render(ev,{invoke,{tag,walk,[_,_,_,[#entry{c=C,d=D}|_]]}},S) ->
                {io_lib:format("~p ~p",[C,D]),S};
            render(ev,{invoke,{tag,read,[A,B]}},S) ->
                {io_lib:format("~P ~P",[A,9,B,9]),S};
            render(ev,{invoke,{tag,find,[A,B|_]}},S) ->
                {io_lib:format("~W ~W",[A,6,B,6]),S};
            render(ev,{completed,{tag,read,2},R},S) ->
                {io_lib:format("~p",[R]),S}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "event_text.erl"));
        var run = Body("render");
        if (run.Count(i => Opcode(i) == SelectTupleArity) != 1
            || run.Count(i => Opcode(i) == SelectValue) != 1
            || run.Count(i => Opcode(i) == GetTail) != 3
            || run.Count(i => Opcode(i) == GetHead) != 2
            || run.Count(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 1) != 4)
        {
            throw new InvalidOperationException(WrongEventText);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMatchRows = "Retain both eager probe results and distinguish a malformed list head from a throwing record access.";

    private static void VerifyMatchRows()
    {
        const string source = """
            -module(match_rows).
            -export([scan/4,choose/1,probe/2,equals/2]).
            -record(item,{key,value,starts,ends,extra}).
            -record(key,{algorithm,first,second,id}).
            -record(algorithm,{name,extra}).
            scan(_,_,_,[]) -> {error,missing};
            scan(A,B,N,[#item{key=#key{algorithm=Alg}=K}=H|T]) ->
                #item{starts=Start,ends=End}=H,
                Mode=match_rows:choose(Alg#algorithm.name),
                Same=N == K#key.id,
                P=equal(match_rows:probe(Mode,A),K#key.first),
                Q=equal(match_rows:probe(Mode,B),K#key.second),
                case Same andalso P andalso Q andalso
                    fresh(Start) == ok andalso valid(End) == ok of
                    true -> {ok,H};
                    false -> scan(A,B,N,T)
                end;
            scan(A,B,N,[_|T]) -> scan(A,B,N,T).
            equal(X,Y) -> match_rows:equals(X,Y).
            equals(_,bad) -> other;
            equals(X,Y) -> X==Y.
            choose(M) -> M.
            probe(M,X) -> self() ! {M,X}, X.
            fresh(yes) -> ok;
            fresh(_) -> {error,old}.
            valid(no) -> {error,early};
            valid(_) -> ok.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "match_rows.erl"));
        var run = Body("scan");
        if (run.Count(i => Opcode(i) == SelectValue) != 2
            || run.Count(i => Opcode(i) == Swap) != 1
            || !run.Any(i => Opcode(i) == BadRecord && Value(Items(i, "Operands").Single()) == 6)
            || !run.Any(i => Opcode(i) == TailLocalCallWithFrame)
            || !run.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 8))
        {
            throw new InvalidOperationException(WrongMatchRows);
        }

        var named = source.Replace("scan(_,_,_,[])", "scan(_A,_B,_N,[])");
        code = Code(CodeGeneration.CompileBeamModule(named, "match_rows.erl"));
        if (!Body("scan").Select(Opcode).SequenceEqual(run.Select(Opcode)))
        {
            throw new InvalidOperationException(WrongMatchRows);
        }

        var pinned = named.Replace("scan(_A,_B,_N,[])", "scan(_A,_A,_N,[])");
        code = Code(CodeGeneration.CompileBeamModule(pinned, "match_rows.erl"));
        if (Body("scan").Select(Opcode).SequenceEqual(run.Select(Opcode)))
        {
            throw new InvalidOperationException(WrongMatchRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongListOffsets = "Delay frames until a list scan chooses an exit and reuse the original cons on the literal branch.";

    private static void VerifyListOffsets()
    {
        const string source = """
            -module(list_offsets).
            -export([shift/2,cut/3,walk/3,group/3]).
            shift(_R,[0|T]) -> [0|T];
            shift(R,[H|T]) -> [(H bsl R)|T].
            cut(Type,0,_) -> [Type];
            cut(Type,O,[H|T]) -> [H|cut(Type,O-1,T)].
            walk(Type,Offset,IDs) -> walk(Type,Offset,IDs,0,[]).
            walk(Type,Offset,[ID|IDs],Bp,Acc) ->
                Sz = length(ID),
                Left = Offset - Bp,
                case Left >= Sz of
                    true -> walk(Type,Offset,IDs,Bp+Sz,[ID|Acc]);
                    false -> [cut(Type,Left,ID)|Acc]
                end.
            group(Type,Offset,IDs) -> group(Type,Offset,IDs,0,[]).
            group(Type,Offset,[ID|IDs],Bp,Acc) ->
                Sz = length(ID),
                Left = Offset - Bp,
                case Left > Sz of
                    true -> group(Type,Offset,IDs,Bp+Sz,[ID|Acc]);
                    false ->
                        X=cut(Type,Left,ID),
                        {[X|Acc],IDs,Bp+Sz}
                end.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "list_offsets.erl"));
        var shift = Body("shift", 2);
        var walk = Body("walk", 5);
        var group = Body("group", 5);
        if (shift.Any(i => Opcode(i) == Allocate)
            || shift.Count(i => Opcode(i) == GetList) != 1
            || !walk.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 1)
            || !group.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 4)
            || !walk.Any(i => Opcode(i) == GetList && Value(Items(i, "Operands").Last()) == 2))
        {
            throw new InvalidOperationException(WrongListOffsets);
        }

        var exported = source.Replace("walk/3,", "walk/5,walk/3,");
        code = Code(CodeGeneration.CompileBeamModule(exported, "list_offsets.erl"));
        if (Body("walk", 5).Select(Opcode).SequenceEqual(walk.Select(Opcode)))
        {
            throw new InvalidOperationException(WrongListOffsets);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongLevelValue = "Propagate length bounds through local forwarding calls and keep the exact zero check for a numeric input.";

    private static void VerifyLevelValue()
    {
        const string source = """
            -module(level_value).
            -export([start/4]).
            start(Kind,N,L,R) ->
                forward(Kind,N,L-N,length(R)).
            forward(a,N,M,K) -> a(N-1,M,K);
            forward(b,N,M,K) -> b(N-1,M,K).
            a(X,Y,0) when Y > 0 -> {done,[64+X+Y]};
            a(X,0,0) -> {done,[0+X]};
            a(X,Y,N) when N > 0 -> {more,[0+X+Y]}.
            b(X,Y,0) when Y > 0 -> {done,[192+X+Y]};
            b(X,0,0) -> {done,[128+X]};
            b(X,Y,N) when N > 0 -> {more,[128+X+Y]}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "level_value.erl"));
        var first = Body("a", 3);
        var second = Body("b", 3);
        if (first.Any(i => Opcode(i) == Allocate)
            || first.Count(i => Opcode(i) == ExactEqualTest) != 2
            || second.Count(i => Opcode(i) == ExactEqualTest) != 2
            || second.Count(i => Opcode(i) == PutList) != 3
            || first.Count(i => Opcode(i) == PutList) != 3)
        {
            throw new InvalidOperationException(WrongLevelValue);
        }

        var external = source.Replace("start/4", "start/4,a/3");
        code = Code(CodeGeneration.CompileBeamModule(external, "level_value.erl"));
        if (Body("a", 3).Select(Opcode).SequenceEqual(first.Select(Opcode)))
        {
            throw new InvalidOperationException(WrongLevelValue);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongIndexFields = "Trim the consumed length input and allocate projected masks only after the first checked operation.";

    private static void VerifyIndexFields()
    {
        const string source = """
            -module(index_fields).
            -export([start/3,collect/2,first/1,last/1]).
            start(Keys,Items,Config) when is_list(Config) ->
                Data=index_fields:collect(Items,Config),
                Rows=read(Keys,length(Items)*8-1),
                join(Rows,Data);
            start(Keys,Items,N) when is_integer(N) ->
                start(Keys,Items,lists:duplicate(N,8)).
            collect(A,B) -> {A,B}.
            read(Keys,N) -> [bounds(K,N) || K <- Keys].
            bounds([K],N) ->
                {index_fields:first(K band 128),
                 index_fields:last(K band 64),
                 N-(K band 63)}.
            first(X) -> X.
            last(X) -> X.
            join(A,B) -> {A,B}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "index_fields.erl"));
        var start = Body("start", 3);
        var bounds = Body("bounds", 2);
        if (start.Count(i => Opcode(i) == TrimFrame) != 1
            || start.Count(i => Opcode(i) == Swap) != 1
            || !start.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 2)
            || !bounds.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 3)
            || !bounds.TakeWhile(i => Opcode(i) != Allocate).Any(i => Opcode(i) == GcBifTwo))
        {
            throw new InvalidOperationException(WrongIndexFields);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDigits = "Share a single integer dispatch for list heads and reuse the last consumed arithmetic operands.";

    private static void VerifyDigits()
    {
        const string source = """
            -module(digits).
            -export([pack/3,run/4]).
            pack(S,N,Max) -> scan(S,N,Max-N,length(S)).
            scan([],0,_,_) -> empty;
            scan([],P,_,_) -> exit({short,P});
            scan(S,0,_,_) -> exit({long,S});
            scan([7|S],P,X,Y) -> scan(S,P-2,X,Y);
            scan([4|S],P,X,Y) -> scan(S,P-2,X,Y);
            scan([6],P,X,Y) -> a(P-2,X,Y);
            scan([3],P,X,Y) -> b(P-2,X,Y);
            scan([V|_],P,_,_) -> exit({bad,{P-2,V}}).
            a(A,B,C) -> {a,A,B,C}.
            b(A,B,C) -> {b,A,B,C}.
            run(N,N,X,_) -> {same,ok,X bsl N};
            run(N,M,X,Y) when N > M -> {above,ok,[Y],N-M,X bsl M};
            run(N,M,X,_) -> {below,ok,M-N,X bsl N}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "digits.erl"));
        var scan = Body("scan", 4);
        var run = Body("run", 4);
        if (scan.Any(i => Opcode(i) == IsNonemptyList)
            || scan.Count(i => Opcode(i) == SelectValue) != 1
            || scan.Count(i => Opcode(i) == GetList) != 1
            || scan.Count(i => Opcode(i) == GcBifTwo) != 5
            || !run.Where(i => Opcode(i) == GcBifTwo)
                .Select(i => Value(Items(i, "Operands").Last()))
                .SequenceEqual([0, 0, 1, 1, 0]))
        {
            throw new InvalidOperationException(WrongDigits);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtSelection = "Project a caught reason once into the outgoing argument and keep the normal return path intact.";

    private static void VerifyCaughtSelection()
    {
        const string source = """
            -module(catch_select).
            -export([wrap/3,retained/2]).
            wrap(A,B,C) ->
                case catch risky(A,B,C) of
                    {'EXIT',missing} -> exit({args,A,B,C});
                    {'EXIT',Reason} -> exit(Reason);
                    Value -> finish(Value)
                end.
            retained(A,B) ->
                case catch other(A,B) of
                    {'EXIT',missing} -> exit({args,A,B});
                    {'EXIT',Reason} -> exit(Reason);
                    Value -> {Value,A}
                end.
            risky(fail,B,_) -> exit(B);
            risky(A,B,C) -> {A,B,C}.
            other(fail,B) -> exit(B);
            other(A,B) -> {A,B}.
            finish(X) -> {ok,X}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "catch_select.erl"));
        var body = Body("wrap", 3);
        var projections = body.Where(i => Opcode(i) == GetTupleElement).ToArray();
        if (projections.Length != 1 || Value(Items(projections[0], "Operands").Last()) != 0
            || !body.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 4)
            || !Body("retained", 2).Any(i => Opcode(i) == PutTuple))
        {
            throw new InvalidOperationException(WrongCaughtSelection);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedContinuations = "Drop tag checks only if each returned arity implies its matching tag.";

    private static void VerifyTaggedContinuations()
    {
        const string source = """
            -module(reverse_tags).
            -export([walk/4,other/4]).
            walk(A,B,C,[D|Ds]) ->
                case next(A,B,C,D) of
                    {go,_,U,F} -> walk(A,U,5,[1,F|Ds]);
                    {last,V,F} -> {V,[F|Ds]};
                    {done,F} -> {[F|Ds]}
                end.
            next(_,{again,X},_,D) -> {go,unused,X,D};
            next(_,stop,C,D) -> {last,C,D};
            next(_,done,_,D) -> {done,D};
            next(_,_,_,_) -> exit(no_choice).
            other(A,B,C,[D|Ds]) ->
                case alt(A,B,C,D) of
                    {go,_,U,F} -> other(A,U,5,[1,F|Ds]);
                    {last,V,F} -> {V,[F|Ds]};
                    {done,F} -> {[F|Ds]}
                end.
            alt(_,{again,X},_,D) -> {go,unused,X,D};
            alt(_,stop,C,D) -> {last,C,D};
            alt(_,done,_,D) -> {done,D};
            alt(_,_,_,D) -> {unexpected,D}.

            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "reverse_tags.erl"));
        var walk = Body("walk", 4);
        var other = Body("other", 4);
        if (!walk.Any(i => Opcode(i) == SelectTupleArity)
            || walk.Any(i => Opcode(i) is ExactEqualTest or IsTuple)
            || walk.Count(i => Opcode(i) == GetTupleElement) != 5
            || other.Count(i => Opcode(i) == ExactEqualTest) != 1)
        {
            throw new InvalidOperationException(WrongTaggedContinuations);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongShiftCursor = "Validate the first mask before allocating and rotate the live recursive arguments without a spill slot.";

    private static void VerifyShiftCursor()
    {
        const string source = """
            -module(shift_cursor).
            -export([take/4]).
            take(P,S,0,Acc) ->
                {lists:reverse(Acc),S,P};
            take(3,[_|S],N,Acc) ->
                take(0,S,N,Acc);
            take(P,[H|T],N,Acc) ->
                Next = [flag(H band 4)|Acc],
                take(P+1,[((H bsl 1) band 7)|T],N-1,Next);
            take(P,S,N,Acc) ->
                exit({short,{P,S,N,Acc}}).
            flag(0) -> low;
            flag(4) -> high.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "shift_cursor.erl"));
        var take = Body("take", 4);
        int mask = Array.FindIndex(take, i => Opcode(i) == GcBifTwo);
        int frame = Array.FindLastIndex(take, i => Opcode(i) == Allocate);
        if (mask < 0 || frame <= mask || Value(Items(take[frame], "Operands").First()) != 5
            || take.Count(i => Opcode(i) == Swap) != 3 || take.Count(i => Opcode(i) == GetList) != 1)
        {
            throw new InvalidOperationException(WrongShiftCursor);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBitRows = "Preserve the original cons across a failed digit selection and share only the invalid-head edge.";

    private static void VerifyBitRows()
    {
        const string source = """
            -module(bit_rows).
            -export([accept/4,deny/4]).
            accept(L,C,R,E) -> scan(true,L,C,R,E).
            deny(L,C,R,E) -> scan(false,L,C,R,E).
            scan(_,[],0,0,E) -> {end_of_data,no,E};
            scan(_,[],0,R,E) -> {remaining,no,R,E};
            scan(_,L,C,0,E) -> {full,no,L,C,E};
            scan(W,[8|L],C,R,E) ->
                scan(W,L,C-1,R-1,E bsl 1);
            scan(W,[9|L],C,R,E) ->
                scan(W,L,C-1,R-1,(E bsl 1)+1);
            scan(true,[3],C,R,E) -> finish(C,R,E,3);
            scan(true,[6],C,R,E) -> finish(C,R,E,6);
            scan(false,[3],C,R,_) -> exit({denied,{3,C,R}});
            scan(false,[6],C,R,_) -> exit({denied,{6,C,R}});
            scan(_,[V|_],C,R,_) -> exit({invalid,{C,R,V}}).
            finish(A,B,C,D) -> {A,B,C,D}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "bit_rows.erl"));
        var scan = Body("scan", 5);
        if (scan.Count(i => Opcode(i) == SelectValue) != 3
            || scan.Count(i => Opcode(i) == GetList) != 3
            || scan.Count(i => Opcode(i) == GcBifTwo) != 7
            || scan.Any(i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongBitRows);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongAppendRows = "Retain the triple across concatenation, keep the failure input and rotate the terminal arguments in place.";

    private static void VerifyAppendRows()
    {
        const string source = """
            -module(append_rows).
            -export([collect/4]).
            collect([],Vals,_,Acc) ->
                lists:reverse(Vals) ++ Acc;
            collect([{Key,stop,N}],Vals,K,Acc) ->
                finish(Key,N,Vals,K,Acc);
            collect([{Key,add,N}|Rs],Vals,K,Acc) ->
                {Front,Remaining,Next}=split(Key,N,Vals,K,[]),
                collect(Rs,Remaining,Next,Front++Acc);
            collect(Rows,_,_,_) -> exit({bad,Rows}).
            finish(A,B,C,D,E) -> {A,B,C,D,E}.
            split(A,B,[C|Cs],D,E) -> {[{A,B,C}|E],Cs,D+1}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "append_rows.erl"));
        var scan = Body("collect", 4);
        if (scan.Count(i => Opcode(i) == SelectValue) != 1
            || scan.Count(i => Opcode(i) == GetList) != 1
            || scan.Count(i => Opcode(i) == Swap) != 3
            || scan.Count(i => Opcode(i) == GetTupleElement && (string)Property(Items(i, "Operands").First(), "Kind") == "y") != 2)
        {
            throw new InvalidOperationException(WrongAppendRows);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtRows = "Delay the catch frame until both final-list exits fail and preserve the original case subject.";

    private static void VerifyCaughtRows()
    {
        const string source = """
            -module(caught_rows).
            -export([split/4]).
            split(_,[7],[],A) -> lists:reverse(A);
            split(_,[X],[],A) -> exit({outer,{unused,X,A}});
            split(_,Xs,[],A) -> exit({outer,{unused,Xs,A}});
            split(P,Xs,[N|Ns],A) ->
                case catch read(P,Xs,N,[]) of
                    {V,Ys,Q} -> split(Q,Ys,Ns,[V|A]);
                    {'EXIT',{outer,{U,R,T,B}}} ->
                        exit({detail,{P,U,Xs,R,N,Ns,T,A,B}})
                end.
            read(P,[H|T],normal,[]) -> {H,T,P};
            read(_,_,stop,[]) -> exit({outer,{a,b,c,d}});
            read(_,_,_,_) -> unknown.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "caught_rows.erl"));
        var scan = Body("split", 4);
        int terminal = Array.FindIndex(scan, op => Opcode(op) == TailExternalCall);
        if (terminal < 1 || Opcode(scan[terminal - 1]) != Line)
        {
            throw new InvalidOperationException(WrongCaughtRows);
        }

        if (scan.Count(i => Opcode(i) == SelectTupleArity) != 1
            || scan.Count(i => Opcode(i) == CaseEnd) != 1
            || !scan.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 6)
            || scan.TakeWhile(i => Opcode(i) != Allocate).Count(i => Opcode(i) == IsNonemptyList) != 2)
        {
            throw new InvalidOperationException(WrongCaughtRows);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongZippedCatches = "Place the protected loop after the cons tests and release the handler before recursive construction.";

    private static void VerifyZippedCatches()
    {
        const string source = """
            -module(zip_jumps).
            -export([reduce/6,walk/3]).
            reduce(_,[],[],4,[1|Xs],_) -> lists:reverse(Xs);
            reduce(A,Xs,Ys,0,Acc,M) ->
                reduce(A,Xs,Ys,4,[1|Acc],M);
            reduce(A,[X|Xs],[Y|Ys],N,Acc,_) ->
                case catch read(A,X,Y,N,Acc) of
                    {'EXIT',B} -> exit(B);
                    {true,R,B} when length(Xs) =:= 0 ->
                        finish(Ys,insert(R,B));
                    {Tag,R,B} ->
                        reduce(A,Xs,Ys,R,B,Tag);
                    {true,B} when length(Xs) =:= 0 ->
                        finish(Ys,B);
                    {Tag,B} ->
                        reduce(A,Xs,Ys,4,[1|B],Tag)
                end;
            reduce(A,[[]],Y,N,B,F) when length(Y)>0 ->
                exit({empty,{A,Y,N,B,F}});
            reduce(A,[],Y,N,B,false) when length(Y)>0 ->
                exit({short,{A,Y,N,B}}).
            read(_,stop,_,_,_) -> exit(stop);
            read(_,finish,Y,_,B) -> {true,Y,B};
            read(_,done,_,_,B) -> {true,B};
            read(_,more,_,_,B) -> {false,B};
            read(_,_,_,N,B) -> {false,N,B}.
            insert(R,B) -> [R|B].
            finish(Y,B) -> {Y,B}.
            walk(X,Y,N) -> step(X,Y,1,N).
            step([],[],_,_) -> [];
            step([H|T],[V|Vs],I,N) ->
                case catch classify(H,V,N-V,
                                    length(T)) of
                    {'EXIT',{R,Info}} -> exit({R,{I,Info}});
                    none ->
                        step(T,Vs,I+1,N-V);
                    {add,X} ->
                        [X|step(T,Vs,I+1,N-V)];
                    {stop,X} -> [X];
                    Else -> exit({other,Else})
                end;
            step(L,[],I,N) -> exit({missing,{L,I,N}});
            step(L,V,I,N) -> exit({bad,{L,V,I,N}}).
            classify(skip,_,_,_) -> none;
            classify(last,V,_,_) -> {stop,V};
            classify(error,V,_,_) -> exit({fail,V});
            classify(other,_,_,_) -> invalid;
            classify(_,_,N,_) -> {add,N}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "zip_jumps.erl"));
        var reduce = Body("reduce", 6);
        var step = Body("step", 4);
        if (reduce.Count(i => Opcode(i) == SelectTupleArity) != 1
            || reduce.Count(i => Opcode(i) == CaseEnd) != 1
            || !reduce.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 4)
            || !step.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 6)
            || !step.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 5)
            || !reduce.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 3))
        {
            throw new InvalidOperationException(WrongZippedCatches);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongInlineGenerators = "Visit explicit inline calls inside comprehension bodies and filters without removing ordinary callees.";

    private static void VerifyInlineGenerators()
    {
        const string source = """
            -module(inline_generators).
            -compile({inline,[shift/1,keep/1]}).
            -export([bytes/1,items/1,shifted/1]).
            bytes(Bin) -> << <<(shift(X)):8>> || <<X>> <= Bin >>.
            items(List) -> [shift(X) || X <- List, keep(X)].
            shifted(X) -> shift(X).
            shift(X) -> X+2.
            keep(X) -> X > 1.
            """;
        var inlined = Names(source);
        var ordinary = Names(source.Replace("-compile({inline,[shift/1,keep/1]}).", "", StringComparison.Ordinal));
        if (inlined.Contains("shift") || inlined.Contains("keep") || !ordinary.Contains("shift") || !ordinary.Contains("keep"))
        {
            throw new InvalidOperationException(WrongInlineGenerators);
        }

        static HashSet<string> Names(string text)
        {
            var image = Code(CodeGeneration.CompileBeamModule(text, "inline_generators.erl"));

            return Items(image, "Functions").Select(fn => (string)Property(fn, "Name")).ToHashSet(StringComparer.Ordinal);
        }
    }

    private const string WrongBitsLoop = "Lift fixed binary generators and resume only a closed remainder loop.";

    private static void VerifyBitsLoop()
    {
        const string source = """
            -module(bits_loop).
            -export([run/1,convert/2,escape/2]).
            run(D) when is_binary(D) -> blocks(D).
            blocks(D) ->
                <<Chunk:(bit_size(D) div 16)/binary-unit:16, Tail/binary>> = D,
                Out = << <<(element(A,{7,8,9})):8,(element(B,{7,8,9})):8>> || <<A,B>> <= Chunk >>,
                finish(Tail, Out).
            finish(<<A,R/binary>>, Acc) ->
                finish(R, <<Acc/binary,(element(A,{7,8,9})):8>>);
            finish(<<>>, Acc) -> Acc.
            convert(D,a) when is_binary(D) -> pairs(D,1);
            convert(D,b) when is_binary(D) -> pairs(D,3).
            pairs(D,K) ->
                <<Chunk:(byte_size(D) div 2)/binary-unit:16, Tail/binary>> = D,
                Out = << <<(element(A+K,{2,3,4,5})):16,(element(B+K,{2,3,4,5})):16>> || <<A,B>> <= Chunk >>,
                rest(Tail,K,Out).
            rest(<<A,R/binary>>,K,Acc) ->
                rest(R,K,<<Acc/binary,(element(A+K,{2,3,4,5})):16>>);
            rest(<<>>,_,Acc) -> Acc.
            escape(<<A,R/binary>>, Acc) ->
                escape(R, <<Acc/binary,(element(A,{7,8,9})):8>>);
            escape(<<>>, Acc) -> Acc.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "bits_loop.erl"));
        var names = Items(code, "Functions").Select(fn => (string)Property(fn, "Name")).ToHashSet(StringComparer.Ordinal);
        if (!names.Contains("-blocks/1-lbc$^0/2-0-") || !names.Contains("-pairs/2-lbc$^0/2-0-")
            || !Body("blocks", 1).Any(i => Opcode(i) == InitializeWritableBinary)
            || !Body("finish", 2).Any(i => Opcode(i) == StartBinaryMatchKnown)
            || !Body("rest", 3).Any(i => Opcode(i) == StartBinaryMatchKnown)
            || Body("escape", 2).Any(i => Opcode(i) == StartBinaryMatchKnown))
        {
            throw new InvalidOperationException(WrongBitsLoop);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedArgs = "Keep the reason live while constructing saved error arguments and share the guarded failure edge.";

    private static void VerifyProtectedArgs()
    {
        const string source = """
            -module(protected_args).
            -export([one/1,spread/2,extend/3,even/1,mode/2,other/1]).
            -compile({inline,[fail/2,reject/1]}).
            one(B) ->
                try binary_to_list(B)
                catch error:R -> fail(R,[B]) end.
            spread(B,{A,N}) ->
                try slice(B,A,N)
                catch error:R -> fail(R,[B,{A,N}]) end;
            spread(B,P) -> reject([B,P]).
            slice(B,A,N) -> binary:part(B,A,N).
            extend(A,B,C) ->
                try update(A,B,C,[])
                catch error:R -> fail(R,[A,B,C]) end.
            update(A,B,C,D) -> binary:replace(A,B,C,D).
            even(B) when byte_size(B) rem 2 =:= 0 ->
                try first(B) catch error:badarg -> reject([B]) end;
            even(B) -> reject([B]).
            first(B) -> binary:first(B).
            mode(B,up) when is_binary(B) -> apply_mode(B,7);
            mode(B,down) when is_binary(B) -> apply_mode(B,2);
            mode(B,M) -> fail(badarg,[B,M]).
            apply_mode(B,K) -> {B,K}.
            other(B) ->
                try binary_to_list(B)
                catch error:R -> fail(R,[other,B]) end.
            fail(R,Args) -> erlang:error(R,Args,[{error_info,#{module => erl_stdlib_errors}}]).
            reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "protected_args.erl"));
        if (!Body("one", 1).Any(i => Opcode(i) == Swap)
            || !Body("spread", 2).Any(i => Opcode(i) == Swap)
            || !Body("extend", 3).Any(i => Opcode(i) == Swap)
            || !Body("mode", 2).Any(i => Opcode(i) == SelectValue)
            || Body("even", 1).Count(i => Opcode(i) == TryCase) != 1
            || Body("other", 1).Count(i => Opcode(i) == PutList) != 2)
        {
            throw new InvalidOperationException(WrongProtectedArgs);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFoldBytes = "Keep private writable folds in registers and preserve externally owned accumulators.";

    private static void VerifyFoldBytes()
    {
        const string source = """
            -module(fold_bytes).
            -export([merge/2,external/3]).
            -compile({inline,[reject/1]}).
            merge([],S) when is_binary(S) -> <<>>;
            merge([X],S) when is_binary(X), is_binary(S) -> X;
            merge([X|Xs]=All,S) when is_binary(S) ->
                try
                    Init = <<>>,
                    build(Xs,S,<<Init/binary,X/binary>>)
                catch
                    error:_ -> reject([All,S])
                end;
            merge(L,S) -> reject([L,S]).
            build([],_,Out) -> Out;
            build([X|Xs],S,Out) -> build(Xs,S,<<Out/binary,S/binary,X/binary>>).
            external([],_,Out) -> Out;
            external([X|Xs],S,Out) -> external(Xs,S,<<Out/binary,S/binary,X/binary>>).
            reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "fold_bytes.erl"));
        if (!Body("merge", 2).Any(i => Opcode(i) == InitializeWritableBinary)
            || Body("build", 3).Any(i => Opcode(i) == Allocate)
            || !Body("build", 3).Any(i => Opcode(i) == TailLocalCall)
            || Body("external", 3).Any(i => Opcode(i) == InitializeWritableBinary))
        {
            throw new InvalidOperationException(WrongFoldBytes);
        }

        var exposed = Code(CodeGeneration.CompileBeamModule(
            source.Replace("-export([merge", "-export([build/3,merge", StringComparison.Ordinal),
            "fold_bytes.erl"
        ));
        if (!Items(Property(code, "Structure"), "Atoms").Cast<string>().Contains("private_append")
            || Items(Property(exposed, "Structure"), "Atoms").Cast<string>().Contains("private_append"))
        {
            throw new InvalidOperationException(WrongFoldBytes);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSliceRows = "Allocate the slice carrier only after distance arithmetic and trim to the live list elements.";

    private static void VerifySliceRows()
    {
        const string source = """
            -module(slice_rows).
            -export([split/2,transform/3,open/3]).
            split(B,Offsets) -> cuts(B,0,Offsets).
            cuts(B,N,[]) -> [binary:part(B,{N,byte_size(B)-N})];
            cuts(B,N,[I|T]) -> [binary:part(B,{N,I-N})|cuts(B,I,T)].
            transform(B,Spans,F) when is_function(F,1) -> ranges(B,Spans,F,0).
            ranges(B,[],_,N) -> [binary:part(B,{N,byte_size(B)-N})];
            ranges(B,[{A,L}|T],F,N) -> [binary:part(B,{N,A-N}),F(binary:part(B,{A,L}))|ranges(B,T,F,A+L)].
            open(B,N,[]) -> [binary:part(B,{N,byte_size(B)-N})];
            open(B,N,[I|T]) -> [binary:part(B,{N,I-N})|open(B,I,T)].
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "slice_rows.erl"));
        if (!Body("cuts", 3).Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 2)
            || !Body("open", 3).TakeWhile(i => Opcode(i) != AllocateHeap).Any(i => Opcode(i) == GcBifTwo)
            || !Body("ranges", 4).Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 4))
        {
            throw new InvalidOperationException(WrongSliceRows);
        }

        if (!Body("cuts", 3).Any(i => Opcode(i) == IsNil))
        {
            throw new InvalidOperationException(WrongSliceRows);
        }

        code = Code(CodeGeneration.CompileBeamModule(
            source.Replace("cuts(B,0,Offsets)", "cuts(B,0,lists:sort(Offsets))", StringComparison.Ordinal),
            "slice_rows.erl"
        ));
        if (Body("cuts", 3).Any(i => Opcode(i) == IsNil) || !Body("open", 3).Any(i => Opcode(i) == IsNil))
        {
            throw new InvalidOperationException(WrongSliceRows);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSliceGuard = "Preserve guard alternatives and share the propagation edge across signed slice arms.";

    private static void VerifySliceGuard()
    {
        const string source = """
            -module(slice_guard).
            -export([take/3]).
            -compile({inline,[fail/2,reject/1]}).
            take(B,N,L) when not is_binary(B); not is_integer(N); not is_integer(L) ->
                reject([B,N,L]);
            take(B,N,0) when N >= 0, N =< byte_size(B) -> [];
            take(B,N,L) when L < 0 ->
                try take(B,N+L,-L)
                catch error:R -> fail(R,[B,N,L]) end;
            take(B,N,L) when L > 0 ->
                try binary_to_list(B,N+1,N+L)
                catch error:R -> fail(R,[B,N,L]) end;
            take(B,N,L) -> reject([B,N,L]).
            fail(R,Args) -> erlang:error(R,Args,[{error_info,#{module => erl_stdlib_errors}}]).
            reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "slice_guard.erl"));
        var take = Body("take", 3);
        if (take.Count(i => Opcode(i) == Raise) != 1 || take.Count(i => Opcode(i) == Swap) != 2
            || take.Count(i => Opcode(i) == TryCase) != 2
            || take.TakeWhile(i => Opcode(i) != Allocate).Count(i => Opcode(i) == BifOne) != 3)
        {
            throw new InvalidOperationException(WrongSliceGuard);
        }

        const string options = """
            -module(option_rows).
            -export([parse/1]).
            parse(L) -> scan(L,{none,false,[]}).
            scan([],{A,B,C}) -> {A,B,C};
            scan([{pair,{X,Y}}|T],{_,B,C}) -> scan(T,{{X,Y},B,C});
            scan([flag|T],{A,_,C}) -> scan(T,{A,true,C});
            scan([{raw,N}|T],{A,B,_}) -> scan(T,{A,B,N});
            scan(_,_) -> throw(bad_option).
            """;
        code = Code(CodeGeneration.CompileBeamModule(options, "option_rows.erl"));
        if (Body("scan", 2).Count(i => Opcode(i) == SelectValue) != 1
            || Body("scan", 2).Any(i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongSliceGuard);
        }

        code = Code(CodeGeneration.CompileBeamModule(
            options.Replace("-export([parse", "-export([scan/2,parse", StringComparison.Ordinal),
            "option_rows.erl"
        ));
        if (!Body("scan", 2).Any(i => Opcode(i) == IsTuple && Value(Items(i, "Operands").Last()) == 1))
        {
            throw new InvalidOperationException(WrongSliceGuard);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && (int)Property(item, "Arity") == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSelectedViews = "Keep identifier guards and check pair projections only when their shape is not proven.";

    private static void VerifySelectedViews()
    {
        const string source = """
            -module(selected_views).
            -export([part/1,format/1]).
            -record(row,{a,b,tail}).
            part({_,Name,Id}) when is_atom(Name) -> {Name,Id};
            part({Key,_,Id}) -> {Key,Id};
            part(P) when is_pid(P); is_port(P) -> {P,node(P)};
            part(P) -> P.
            format(X) ->
                R=prepare(X),
                {{A,B},{C,D}}=both(R#row.a,R#row.b),
                {ready,R#row{a=io_lib:format("~w:~w",[A,B]),b=io_lib:format("~w:~w",[C,D])}}.
            prepare(#row{}=R) -> R#row{tail=true}.
            both(A,B) ->
                case {part(A),part(B)} of
                    {{_,_},{_,_}}=Pair -> Pair;
                    {{X,Y},V} -> {{X,Y},{V,Y}};
                    {V,{X,Y}} -> {{V,Y},{X,Y}};
                    {X,Y} -> {{X,missing},{Y,missing}}
                end.
            """;
        const int identifierBits = (1 << 8) | (1 << 9) | (1 << 10);
        var image = CodeGeneration.CompileBeamModule(source, "selected_views.erl");
        var code = Code(image);
        var part = Body("part");
        var format = Body("format");
        var identifier = Items(part.Single(i => Opcode(i) == BifOne), "Operands").ElementAt(2);
        if (Property(identifier, "TypeIndex") is not int index
            || BeamAdjacentNumericResultChecks.ReadOperandTypeBits(image, index) != identifierBits
            || part.Any(i => Opcode(i) == Allocate) || part.Count(i => Opcode(i) == TestArity) != 1
            || !part.Any(i => Opcode(i) == IsPort) || !part.Any(i => Opcode(i) == IsPid)
            || format.Any(i => Opcode(i) == BadMatch || Opcode(i) == BadRecord)
            || format.Count(i => Opcode(i) == UpdateRecord) != 1)
        {
            throw new InvalidOperationException(WrongSelectedViews);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongKeyViews = "Share the outer tuple tests but preserve the whole selector on case failure.";

    private static void VerifyKeyViews()
    {
        const string source = """
            -module(key_views).
            -export([lookup/1,change/1]).
            -record(item,{key,values}).
            lookup(L) ->
                case lists:keysearch(data,1,L) of
                    {value,{data,{A,B,X}}} -> {A,B,change_value(X)};
                    {value,{data,off}} -> disabled;
                    {value,{data,_Other}} -> missing;
                    false -> missing
                end.
            change(#item{key=K,values=L}=R) ->
                case lists:keysearch(data,1,L) of
                    {value,{data,V}} -> R#item{key=combine(K,V)};
                    false -> R
                end.
            change_value(N) -> N+2.
            combine(A,B) -> {A,B}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "key_views.erl"));
        var lookup = Body("lookup");
        var update = Body("change");
        if (lookup.Count(i => Opcode(i) == IsTaggedTuple) != 2
            || !lookup.Any(i => Opcode(i) == CaseEnd)
            || !update.Any(i => Opcode(i) == CaseEnd)
            || update.Any(i => Opcode(i) == TrimFrame)
            || !update.Any(i => Opcode(i) == UpdateRecord))
        {
            throw new InvalidOperationException(WrongKeyViews);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPairViews = "Keep the original selector for unmatched values and retain unproven pair checks.";

    private static void VerifyPairViews()
    {
        const string source = """
            -module(pair_views).
            -export([map/1,forward/2,unknown/2,echo/2]).
            -record(frame,{left,flag,right}).
            map(X) ->
                case extract(X) of
                    {A,B,C} -> {A,B,adjust(C)};
                    Other -> Other
                end.
            extract({wrap,X}) -> X.
            adjust(X) -> X + 1.
            forward(F,Context) ->
                {L,R}=both(F#frame.left,F#frame.right),
                finish(F,L,R,Context).
            unknown(F,Context) ->
                {L,R}=pair_views:echo(F#frame.left,F#frame.right),
                finish(F,L,R,Context).
            echo(X,_) -> X.
            finish(F,L,R,Context) -> {F,L,R,Context}.
            both(A,B) ->
                case {part(A),part(B)} of
                    {{_,_},{_,_}}=Pair -> Pair;
                    {{X,Y},V} -> {{X,Y},{V,Y}};
                    {V,{X,Y}} -> {{V,Y},{X,Y}};
                    {X,Y} -> {{X,missing},{Y,missing}}
                end.
            part({K,V}) -> {K,V};
            part(A) -> A.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "pair_views.erl"));
        var map = Body("map");
        if (Body("forward").Any(i => Opcode(i) == BadMatch)
            || !Body("unknown").Any(i => Opcode(i) == BadMatch)
            || Body("both").Count(i => Opcode(i) == TestArity) != 3
            || map.Count(i => Opcode(i) == Return) != 2
            || Array.FindIndex(map, i => Opcode(i) == Move) >= Array.FindIndex(map, i => Opcode(i) == IsTuple))
        {
            throw new InvalidOperationException(WrongPairViews);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTrimCycle = "Preserve live stack values and schedule the consumed tuple before the tail dispatch.";

    private static void VerifyTrimCycle()
    {
        const string source = """
            -module(swap_trim).
            -export([render/3,keep/3,route/2,build/2]).
            render(A,B,C) -> atom_to_list(A) ++ ":" ++ pair(B,C).
            keep(A,B,C) -> {atom_to_list(A),pair(B,C),C}.
            pair(B,C) -> atom_to_list(B) ++ integer_to_list(C).
            route(K,{X,Y,Z}) -> route(K,X,Y,Z);
            route(K,V) -> swap_trim:build(fallback,[K,V]).
            route(one,X,Y,Z) -> "a" ++ render(X,Y,Z);
            route(two,X,Y,Z) -> "abcde" ++ render(X,Y,Z);
            route(three,X,Y,Z) -> "abcd" ++ render(X,Y,Z).
            build(K,L) -> {K,L}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "swap_trim.erl"));
        const string guarded = """
            -module(checked_moves).
            -export([run/3,finish/2]).
            run([_|_]=Xs,Src,Env) ->
                Changes=collect(Xs,Env),
                checked_moves:finish(translate(Src,Env),Changes).
            collect(Xs,Env) -> {Xs,Env}.
            translate(Src,Env) -> {Src,Env}.
            finish(A,B) -> {A,B}.
            """;
        var guardedCode = Code(CodeGeneration.CompileBeamModule(guarded, "checked_moves.erl"));
        if (!Items(guardedCode, "Instructions").Any(i => Opcode(i) == Swap))
        {
            throw new InvalidOperationException(WrongTrimCycle);
        }

        var render = Body("render", 3);
        var pair = Body("route", 2);
        var select = Body("route", 4);
        if (!render.Any(i => Opcode(i) == Swap) || !render.Any(i => Opcode(i) == TrimFrame)
            || Body("keep", 3).Any(i => Opcode(i) == TrimFrame)
            || pair.Any(i => Opcode(i) == Allocate) || pair.Count(i => Opcode(i) == Swap) != 2
            || select.Count(i => Opcode(i) == LocalCall) != 3
            || select.Zip(select.Skip(1)).Count(pair => Opcode(pair.First) == Line && Opcode(pair.Second) == LocalCall) != 3
            || !select.Any(i => Opcode(i) == SelectValue) || select.Count(i => Opcode(i) == TestHeap) != 2)
        {
            throw new InvalidOperationException(WrongTrimCycle);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && Convert.ToInt32(Property(item, "Arity")) == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTupleFields = "Keep the second tuple across the call and reserve list cells before projecting its fields.";

    private static void VerifyTupleFields()
    {
        const string source = """
            -module(tuple_fields).
            -export([read/2,project/2,alias/2,build/2,callback/0]).
            read({A,_,_},{_,D}) -> tuple_fields:build(read,[A,D]).
            project({A,B,C},{D,E}) -> tuple_fields:build(project,[combine(A,B,C),D,E]).
            combine(A,B,C) -> {A,B,C}.
            alias({A,_},{A,D}) -> tuple_fields:build(alias,[A,D]).
            build(Tag,Items) -> {Tag,Items}.
            callback() -> fun({_,A},{B,_,C}) -> tuple_fields:build(callback,[A,B,C]) end.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "tuple_fields.erl"));
        var read = Body("read");
        var project = Body("project");
        var callback = Body("-callback/0-fun-0-");
        if (Array.FindIndex(callback, i => Opcode(i) == TestHeap) >= Array.FindIndex(callback, i => Opcode(i) == GetTupleElement)
            || Array.FindIndex(read, i => Opcode(i) == TestHeap) >= Array.FindIndex(read, i => Opcode(i) == GetTupleElement)
            || project.Count(i => Opcode(i) == Swap) != 2
            || project.SkipWhile(i => Opcode(i) != TestHeap).Count(i => Opcode(i) == GetTupleElement) != 2
            || !Body("alias").Any(i => Opcode(i) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongTupleFields);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScopeVisit = "Share guard failure only after proving the record shape and the returned pair.";

    private static void VerifyScopeVisit()
    {
        const string source = """
            -module(scope_visit).
            -export([visit/2,stop/1,open/1]).
            -record(block,{args,tail,extra}).
            -record(bind,{args,tail,extra}).
            -record(loop,{args,tail}).
            -record(env,{names,saved}).
            -define(ACTIVE(S), S#env.saved =/= off).
            visit(#block{args=A}=N,S) ->
                case lists:foldl(fun collect/2,[],A) of
                    [] when ?ACTIVE(S) ->
                        V=names(A),
                        {N,extend(V,S)};
                    [] -> {N,S};
                    K ->
                        V=names(A),
                        E=extend(V,S),
                        T=add(K,E),
                        #env{names=P,saved=Old}=T,
                        R=T#env{names=lists:append(V,P),saved={resume,A,K,P,Old}},
                        {N#block{args=[]},R}
                end;
            visit(#bind{args=A}=N,S) when ?ACTIVE(S) -> {N,extend(names(A),S)};
            visit(#loop{args=A}=N,S) when ?ACTIVE(S) -> {N,extend(names(A),S)};
            visit(N,S) when ?ACTIVE(S) ->
                case scope_visit:stop(N) of
                    true -> done;
                    false ->
                        case scope_visit:open(N) of
                            false -> {N,S};
                            true ->
                                X=key(N),
                                Y=values(N),
                                case find(X,Y,S) of
                                    {Name,T} -> {make(info(N),Name),T};
                                    absent -> {N,S}
                                end
                        end
                end;
            visit(N,S) -> {N,S}.
            collect(skip,A) -> A;
            collect(X,A) -> [X|A].
            names(A) -> lists:reverse(A).
            extend(V,S) -> S#env{names=V}.
            add([H|_],S) -> S#env{names=[H]}.
            stop(stop) -> true;
            stop(bad) -> other;
            stop(_) -> false.
            open({item,_}) -> true;
            open(_) -> false.
            key({item,K}) -> K.
            values(_) -> [].
            find(skip,_,_) -> absent;
            find(K,_,S) -> {K,S}.
            make(A,B) -> {A,B}.
            info(_) -> found.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "scope_visit.erl"));
        var walk = Body("visit");
        if (walk.Count(i => Opcode(i) == IsTaggedTuple) != 4
            || walk.Count(i => Opcode(i) == UpdateRecord) != 2
            || walk.Count(i => Opcode(i) == TrimFrame) < 4
            || walk.Count(i => Opcode(i) == CaseEnd) != 2)
        {
            throw new InvalidOperationException(WrongScopeVisit);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReportedWalk = "Preserve the raw exception and defer pair projection until after the protected effect.";

    private static void VerifyReportedWalk()
    {
        const string source = """
            -module(reported_walk).
            -export([run/1,walk/4]).
            -record(key,{info,id}).
            -record(state,{entries=#{},seen=sets:new(),temp=none}).
            run({#key{id={X,Y}}=K,Input}) ->
                try
                    put(probe,0),
                    {Result,_}=reported_walk:walk(fun enter/2,fun leave/2,#state{},Input),
                    erase(probe),
                    {K,Result}
                catch
                    Class:Reason:Stack ->
                        report(context,[X,Y]),
                        erlang:raise(Class,Reason,Stack)
                end.
            enter(X,S) -> {X,S}.
            leave(X,S) -> {X,S}.
            walk(_,_,_,bad) -> invalid;
            walk(_,_,_,failed) -> throw(aborted);
            walk(A,B,S,X) -> {V,T}=A(X,S),B(V,T).
            report(Key,Values) -> put(Key,Values).
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "reported_walk.erl"));
        var walk = Body("run");
        if (!walk.Any(i => Opcode(i) == RawRaise)
            || walk.Any(i => Opcode(i) == BuildStacktrace)
            || walk.TakeWhile(i => Opcode(i) != IsTaggedTuple).Count(i => Opcode(i) == GetTupleElement) != 2
            || Array.FindIndex(walk, i => Opcode(i) == IsTaggedTuple) >= Array.FindIndex(walk, i => Opcode(i) == Allocate)
            || Array.FindIndex(walk, i => Opcode(i) == TryEnd) >= Array.FindLastIndex(walk, i => Opcode(i) == GetTupleElement))
        {
            throw new InvalidOperationException(WrongReportedWalk);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDepthWalk = "Enter the recursive frame only on the general child and keep the original depth across both calls.";

    private static void VerifyDepthWalk()
    {
        const string source = """
            -module(depth_walk).
            -export([walk/2]).
            -record(link,{meta,target,info}).
            -record(value,{meta,term}).
            walk(Kind,Nodes) -> descend(Nodes,[],Kind,6).
            descend(_,_,_,0) -> rejected;
            descend([#link{target=X}|T],A,K,N) -> descend([X|T],A,K,N-1);
            descend([#value{term=X}|T],A,K,N) -> descend(T,[[entry,X]|A],K,N-1);
            descend([H|T],A,K,N) ->
                case is_node(H) of
                    true ->
                        case descend(children(H),[],kind(H),N-1) of
                            {done,Key} -> descend(T,[Key|A],K,N-1);
                            rejected -> rejected
                        end;
                    false -> rejected
                end;
            descend([],A,K,_) -> {done,[K|A]}.
            is_node({node,_,_}) -> true;
            is_node(_) -> false.
            children({node,_,C}) -> C.
            kind({node,K,_}) -> K.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "depth_walk.erl"));
        var walk = Body("descend");
        if (!walk.Any(i => Opcode(i) == SelectTupleArity)
            || !walk.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 5)
            || walk.Count(i => Opcode(i) == GcBifTwo) != 4
            || walk.Any(i => Opcode(i) == CaseEnd)
            || Array.FindIndex(walk, i => Opcode(i) == SelectTupleArity) >= Array.FindIndex(walk, i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongDepthWalk);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordReturn = "Check nested state before allocating and preserve the fallback for the same outer tag.";

    private static void VerifyRecordReturn()
    {
        const string source = """
            -module(record_return).
            -export([post/2]).
            -record(branch,{info,value,group,rest}).
            -record(leaf,{info,value,tail}).
            -record(label,{info,value,tag,extra}).
            -record(state,{map=#{},seen=[],data=none}).
            post(#branch{}=Node,#state{data={previous,Original,Keys,V,T}}=S) ->
                {S1,Values}=take(Keys,S),
                Changed=apply_values(Original,Values),
                S2=restore(S1#state{seen=V,data=T}),
                {Node#branch{value=Changed},S2};
            post(#branch{}=Node,S) -> {Node,restore(S)};
            post(#label{}=Node,S) -> {Node,restore(S)};
            post(#leaf{}=Node,S) -> {Node,restore(S)};
            post(Node,S) -> {Node,S}.
            take(Keys,#state{map=M}=S) -> {S#state{map=maps:without(Keys,M)},maps:with(Keys,M)}.
            apply_values(A,B) -> maps:merge(A,B).
            restore(#state{data=none}=S) -> S;
            restore(#state{data={saved,T}}=S) -> S#state{data=T}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "record_return.erl"));
        var post = Body("post");
        if (post.Count(i => Opcode(i) == IsTaggedTuple) != 2
            || post.Count(i => Opcode(i) == UpdateRecord) != 2
            || post.Any(i => Opcode(i) == BadMatch)
            || !post.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").Last()) == 2))
        {
            throw new InvalidOperationException(WrongRecordReturn);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTreeFold = "Share only common projections across distinct tags and keep the original children through recursive mapfold.";

    private static void VerifyTreeFold()
    {
        const string source = """
            -module(tree_fold).
            -export([walk/2,rebuild/2]).
            -record(branch,{meta,left,right}).
            -record(wrap,{meta,path,item}).
            -record(box,{meta,children}).
            -record(leaf,{meta,src,item,id}).
            -record(group,{meta,id,children,flags}).
            walk(#box{children=Items},Acc) ->
                Next=visit(box,Items,Acc),
                lists:foldl(fun walk/2,Next,Items);
            walk(#branch{left=L,right=R},Acc) ->
                Next=visit(branch,[L,R],Acc),
                walk(R,walk(L,Next));
            walk(#wrap{item=Item},Acc) -> walk(Item,Acc);
            walk(#group{children=Items},Acc) -> lists:foldl(fun walk/2,Acc,Items);
            walk(#leaf{item=Item},Acc) -> walk(Item,Acc);
            walk(_,Acc) -> Acc.
            visit(Tag,Items,Acc) -> [{Tag,length(Items)}|Acc].
            rebuild(#box{meta=A,children=Items}=T,Acc) ->
                {New,Next}=lists:mapfoldl(fun rebuild/2,Acc,Items),
                finish(box,Items,A,T#box{children=New},Next);
            rebuild(#branch{meta=A,left=L,right=R}=T,Acc) ->
                {X,N1}=rebuild(L,Acc),
                {Y,N2}=rebuild(R,N1),
                finish(branch,[L,R],A,T#branch{left=X,right=Y},N2);
            rebuild(#wrap{item=Item}=T,Acc) ->
                {X,N}=rebuild(Item,Acc),
                {T#wrap{item=X},N};
            rebuild(#group{children=Items}=T,Acc) ->
                {New,N}=lists:mapfoldl(fun rebuild/2,Acc,Items),
                {T#group{children=New},N};
            rebuild(#leaf{item=Item}=T,Acc) ->
                {X,N}=rebuild(Item,Acc),
                {T#leaf{item=X},N};
            rebuild(Item,Acc) -> {Item,Acc}.
            finish(Tag,Items,Meta,T,Acc) -> {T,[{Tag,length(Items),Meta}|Acc]}.
            """;
        var code = Code(CodeGeneration.CompileBeamModule(source, "tree_fold.erl"));
        var walk = Body("walk");
        var rebuild = Body("rebuild");
        if (!walk.Any(i => Opcode(i) == SelectTupleArity)
            || !rebuild.Any(i => Opcode(i) == SelectTupleArity)
            || walk.Any(i => Opcode(i) == BadMatch)
            || rebuild.Count(i => Opcode(i) == UpdateRecord) != 5
            || rebuild.Any(i => Opcode(i) == BadMatch)
            || rebuild.Count(i => Opcode(i) == IsTuple) != 1)
        {
            throw new InvalidOperationException(WrongTreeFold);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCachedRecord = "Keep the record through the lookup and project its map only after the counter is stored.";

    private static void VerifyCachedRecord()
    {
        const string source = """
            -module(key_cache).
            -export([run/3, fresh/2]).
            -record(cache,{entries=#{},seen=[],temp=none}).
            run(Kind,Parts,M) -> lookup(Kind,Parts,#cache{entries=M}).
            lookup(Kind,Parts,#cache{entries=Map}=State) ->
                case key(Parts,[],Kind,8) of
                    {ok,K} ->
                        case Map of
                            #{K:=pending} -> create(K,State);
                            #{K:=V} -> {V,State};
                            #{} -> error
                        end;
                    error -> error
                end.
            key([H|T],A,K,N) when N>0 -> key(T,[H|A],K,N-1);
            key([],A,K,_) -> {ok,[K|A]};
            key(_,_,_,_) -> error.
            create(K,#cache{entries=M}=State) ->
                Counter=get(sequence),
                Name=list_to_atom("id" ++ integer_to_list(Counter)),
                put(sequence,Counter+1),
                {Name,State#cache{entries=maps:put(K,Name,M)}}.
            fresh(K,#cache{entries=M}=State) ->
                Counter=get(sequence),
                Name=list_to_atom("var" ++ integer_to_list(Counter)),
                put(sequence,Counter+1),
                {Name,State#cache{entries=maps:put(K,Name,M)}}.
            """;
        var directory = Directory.CreateTempSubdirectory("key_cache_");
        try
        {
            string path = Path.Combine(directory.FullName, "key_cache.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var code = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var lookup = Body("lookup");
            var create = Body("create");
            var fresh = Body("fresh");
            var atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
            if (Hint(create) != "inplace" || Hint(fresh) != "reuse"
                || lookup.Count(i => Opcode(i) == GetMapElements) != 1
                || lookup.Count(i => Opcode(i) == IsMap) != 1
                || !lookup.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 1)
                || create.Any(i => Opcode(i) == IsTaggedTuple) || !fresh.Any(i => Opcode(i) == IsTaggedTuple)
                || !create.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 3)
                || create.TakeWhile(i => Opcode(i) != GetTupleElement).Count(i => Opcode(i) == ExternalCall) != 3
                || !fresh.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").Last()) == 2))
            {
                throw new InvalidOperationException(WrongCachedRecord);
            }

            string Hint(object[] body) => atoms[(int)Value(Items(body.Single(i => Opcode(i) == UpdateRecord), "Operands").First())];

            object[] Body(string name)
            {
                var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
                int first = (int)Property(fn, "FirstInstructionIndex");
                int end = (int)Property(fn, "EndInstructionIndex");

                return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongFoldRemainder = "Use the mapfold pair only after the call, preserving the untrusted input and failed size match.";

    private static void VerifyFoldRemainder()
    {
        const string source = """
            -module(fold_check).
            -export([consume/2, collect/2]).
            collect(Items,Keys) ->
                {_,Pairs}=take(Keys,[],[]),
                checked(Items,Pairs).
            take([K|Ks],M,A) -> take(Ks,M,[{K,used}|A]);
            take([],M,A) -> {M,A}.
            checked(Items,[]) -> Items;
            checked(Items,Keys) ->
                {Done,Left}=lists:mapfoldl(fun remove/2, maps:from_list(Keys), Items),
                0 = map_size(Left),
                Done.
            consume(Items,[]) -> Items;
            consume(Items,Keys) ->
                {Done,Left}=lists:mapfoldl(fun remove/2, maps:from_list(Keys), Items),
                0 = map_size(Left),
                Done.
            remove(K,M) -> {K,maps:remove(K,M)}.
            """;
        var directory = Directory.CreateTempSubdirectory("fold_check_");
        try
        {
            string path = Path.Combine(directory.FullName, "fold_check.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var code = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var known = Body("checked");
            var general = Body("consume");
            if (!TypedList(known) || TypedList(general)
                || !known.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").Last()) == 0)
                || general.Any(i => Opcode(i) == IsTuple)
                || Array.FindIndex(known, i => Opcode(i) == GcBifOne) >= Array.FindLastIndex(known, i => Opcode(i) == GetTupleElement)
                || !general.Any(i => Opcode(i) == BadMatch && Value(Items(i, "Operands").Last()) == 1))
            {
                throw new InvalidOperationException(WrongFoldRemainder);
            }

            static bool TypedList(object[] body)
            {
                var input = Items(body.Single(i => Opcode(i) == IsNil), "Operands").Last();

                return input.GetType().GetProperty("TypeIndex")!.GetValue(input) is int;
            }

            object[] Body(string name)
            {
                var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
                int first = (int)Property(fn, "FirstInstructionIndex");
                int end = (int)Property(fn, "EndInstructionIndex");

                return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongUniqueAccumulator = "Only a successful membership test proves its map. Keep empty folds independent of the callback result.";

    private static void VerifyUniqueAccumulator()
    {
        const string source = """
            -module(unique_acc).
            -export([start/2,insert/2,ensure/2,wrong/3]).
            -record(store,{items=#{},seen=[],prev=empty}).
            start(Keys, D) -> add(Keys,#store{items=D}).
            add(Keys,#store{items=M}=S) ->
                Result=lists:foldl(fun(Key, Acc) ->
                    false = maps:is_key(Key, Acc),
                    maps:put(Key, 0, Acc)
                end, M, Keys),
                S#store{items=Result}.
            insert(K,M) ->
                false = maps:is_key(K,M),
                maps:put(K,marker,M).
            ensure(K,M) ->
                true = maps:is_key(K,M),
                maps:put(K,changed,M).
            wrong(K,M,N) ->
                false = maps:is_key(K,M),
                maps:put(K,another,N).
            """;
        var directory = Directory.CreateTempSubdirectory("unique_acc_");
        try
        {
            string path = Path.Combine(directory.FullName, "unique_acc.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var code = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var fold = Body("add");
            var update = Items(fold.Single(i => Opcode(i) == UpdateRecord), "Operands").ToArray();
            var atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
            var operand = update.Last();
            if (atoms[(int)Value(update.First())] != "inplace"
                || operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is int
                || !Body("-add/2-anonymous-0-").Any(i => Opcode(i) == PutMapAssoc)
                || fold.Count(i => Opcode(i) == Swap) != 2
                || !fold.Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 1)
                || !Body("insert").Any(i => Opcode(i) == PutMapAssoc)
                || !Body("ensure").Any(i => Opcode(i) == PutMapAssoc)
                || Body("wrong").Any(i => Opcode(i) == PutMapAssoc))
            {
                throw new InvalidOperationException(WrongUniqueAccumulator);
            }

            var disabled = profile with { RecordedCompileOptions = [Term.A(CompilerOptionNames.DisableCoreOptimization)] };
            code = Code(CodeGeneration.CompileBeamFile(path, buildProfile: disabled));
            if (Body("insert").Any(i => Opcode(i) == PutMapAssoc)
                || !Body("insert").Any(i => Opcode(i) == ExternalCall))
            {
                throw new InvalidOperationException(WrongUniqueAccumulator);
            }

            object[] Body(string name)
            {
                var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
                int first = (int)Property(fn, "FirstInstructionIndex");
                int end = (int)Property(fn, "EndInstructionIndex");

                return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongStateProducts = "Keep argument construction before default calls and defer the surviving tuple field.";

    private static void VerifyStateProducts()
    {
        const string source = """
            -module(state_products).
            -export([start/2,choose/2,raw/2]).
            -record(bucket,{data=#{},seen=sets:new(),path=empty}).
            start(Keys,D) -> S=#bucket{data=D}, {S,dispatch(Keys,S)}.
            dispatch(Keys,#bucket{data=D}=State) ->
                {D1,Items}=reduce(Keys,D,[]),
                {State#bucket{data=D1},Items}.
            reduce([K|T],D,A) -> reduce(T,D,[K|A]);
            reduce([],D,A) -> {D,A}.
            choose(Set,#bucket{seen=S}=B) ->
                case sets:is_disjoint(Set,S) of
                    true -> B#bucket{path={previous,B#bucket.path}};
                    false -> create({resume,B})
                end.
            create(Label) -> #bucket{path=Label}.
            raw(Set,#bucket{seen=S}=B) ->
                case sets:is_disjoint(Set,S) of
                    true -> B#bucket{path={previous,B#bucket.path}};
                    false -> #bucket{path={resume,B}}
                end.
            """;
        var directory = Directory.CreateTempSubdirectory("state_products_");
        try
        {
            string path = Path.Combine(directory.FullName, "state_products.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var code = Code(CodeGeneration.CompileBeamFile(path, buildProfile: profile));
            var dispatch = Body("dispatch");
            var choose = Body("choose");
            var raw = Body("raw");
            if (Array.FindIndex(dispatch, i => Opcode(i) == UpdateRecord) >= Array.FindLastIndex(dispatch, i => Opcode(i) == GetTupleElement)
                || !dispatch.Any(i => Opcode(i) == UpdateRecord)
                || Value(Items(choose.First(i => Opcode(i) == Allocate), "Operands").First()) != 1
                || !ConstructsBeforeDefault(choose) || ConstructsBeforeDefault(raw))
            {
                throw new InvalidOperationException(WrongStateProducts);
            }

            static bool ConstructsBeforeDefault(object[] instructions) =>
                instructions.SkipWhile(i => Opcode(i) != UpdateRecord).TakeWhile(i => Opcode(i) != ExternalCall)
                    .Any(i => Opcode(i) == PutTuple);

            object[] Body(string name)
            {
                var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
                int first = (int)Property(fn, "FirstInstructionIndex");
                int end = (int)Property(fn, "EndInstructionIndex");

                return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongTakeEdges = "Share proven take alternatives and retain failures for opaque calls and unequal record shapes.";

    private static void VerifyTakeEdges()
    {
        const string source = """
            -module(take_edges).
            -export([drop/3,bind/5,unwrap/1,pop/2]).
            -record(box,{items,marker}).
            pop(K,M) -> drop(K,M,[]).
            drop([K|T],M,A) ->
                case maps:take(K,M) of
                    {none,N} -> drop(T,N,A);
                    {V,N} -> drop(T,N,[{K,V}|A])
                end;
            drop([],M,A) -> {M,A}.
            bind(A,B,C,D,M) ->
                case pick(A,B) of
                    {yes,K} ->
                        case maps:take(K,M) of
                            {V,N} ->
                                R=proplists:get_value(C,V),
                                {maps:put(C,R,D),N};
                            error -> {D,M}
                        end;
                    no -> {D,M}
                end.
            pick(true,B) -> {yes,B};
            pick(_,_) -> no.
            unwrap(#box{marker=empty}=S) -> S;
            unwrap(#box{marker={save,V}}=S) -> S#box{marker=V};
            unwrap(#box{marker={give,V}}) -> V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "take_edges.erl"));
        var drop = Body("drop");
        var bind = Body("bind");
        var unwrap = Body("unwrap");
        if (drop.Any(i => Opcode(i) == TestArity) || drop.Count(i => Opcode(i) == CaseEnd) != 1
            || Value(Items(drop.First(i => Opcode(i) == Allocate), "Operands").First()) != 3
            || bind.Count(i => Opcode(i) == IsTuple) != 2 || bind.Any(i => Opcode(i) is TestArity or CaseEnd)
            || unwrap.Count(i => Opcode(i) == SelectValue) != 1 || unwrap.Any(i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongTakeEdges);
        }

        var changed = source.Replace("maps:take", "service:take", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "take_edges.erl"));
        if (!Body("drop").Any(i => Opcode(i) == TestArity) || !Body("bind").Any(i => Opcode(i) == CaseEnd))
        {
            throw new InvalidOperationException(WrongTakeEdges);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBoundCalls = "Inline bounded calls with immutable operands and retain the named callback and recursive worker.";

    private static void VerifyBoundCalls()
    {
        const string source = """
            -module(bound_calls).
            -export([collect/1,route/2,another/2,join/2,start/1,new/1]).
            -record(bucket,{index=#{},seen=sets:new(),label}).
            collect(Xs)->gather(Xs).
            gather(Xs)->lists:foldl(fun add/2,[],Xs).
            add(X,A)->[X|A].
            route(A,B)->step(A,B).
            another(A,B)->step(A,B).
            step(A,B)->walk(B,[],A,3).
            walk([H|T],L,A,N) when N>0->walk(T,[H|L],A,N-1);
            walk(_,L,A,_)->{A,L}.
            join(A,B)->combine(A,B).
            combine(A,B)->sets:union(A,B).
            start(X)->bucket({seed,X}).
            new(X)->bucket(X).
            bucket(Tag)->#bucket{label=Tag}.
            """;
        const string cases = """
            -module(fold_payload).
            -export([put_if/2]).
            put_if(V,T) -> case pick(V) of {yes,H} -> [H|T]; none -> T end.
            pick({ok,X}) -> {yes,X};
            pick(_) -> none.
            """;
        if (CountTags(cases) != 0 || CountTags(cases.Replace("pick(_) -> none", "pick(_) -> get(unknown)", StringComparison.Ordinal)) == 0)
        {
            throw new InvalidOperationException(WrongBoundCalls);
        }

        static int CountTags(string text)
        {
            var code = Code(CodeGeneration.CompileBeamModule(text, "fold_payload.erl"));
            var entry = Items(code, "Functions").Single(f => (string)Property(f, "Name") == "put_if");
            int first = (int)Property(entry, "FirstInstructionIndex");
            int end = (int)Property(entry, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).Count(instruction => Opcode(instruction) == IsTaggedTuple);
        }

        var directory = Directory.CreateTempSubdirectory("bound_calls_");
        try
        {
            string path = Path.Combine(directory.FullName, "bound_calls.erl");
            File.WriteAllText(path, source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                path,
                directory.FullName,
                [],
                [],
                RecordedCompileOptions: [Term.A(CompilerOptionNames.Inline)]
            );
            var selected = Names(profile);
            var excluded = Names(profile with { RecordedCompileOptions = [Term.A(CompilerOptionNames.NoInline)] });
            if (!selected.Contains("add") || !selected.Contains("walk") || selected.Overlaps(["bucket", "combine", "gather", "step"])
                || !excluded.IsSupersetOf(["bucket", "combine", "gather", "step"]))
            {
                throw new InvalidOperationException(WrongBoundCalls);
            }

            HashSet<string> Names(BeamReleaseBuildProfile options) =>
                Items(Code(CodeGeneration.CompileBeamFile(path, buildProfile: options)), "Functions")
                    .Select(item => (string)Property(item, "Name")).ToHashSet();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WrongJoinedPaths = "Keep tuple fields and state alive through joins and retain checks on open record arguments.";

    private static void VerifyJoinedPaths()
    {
        const string source = """
            -module(join_paths).
            -export([render/3,begin_path/5]).
            -record(ctx,{owner,target,used}).
            render(S,N,Env) ->
                {A,B}=split(S),
                Key=lists:append(A,N),
                {First,Second}=split(Key),
                U=proplists:get_value(Key,Env),
                Text=if B =:= [] -> "<code>" ++ A ++ "</code>"; true -> B end,
                Flag=case proplists:is_defined(Key,Env) of true -> "*"; false -> "" end,
                lists:flatten(io_lib:format("~p ~p ~p ~p ~p",[First,Second,U,Flag,Text])).
            split(S) -> lists:split(1,S).
            begin_path(Key,Arg,N,D,Env) ->
                S=#ctx{owner=self(),target=Env,used=sets:new()},
                walk({Key,Arg},N,D,S,[]).
            walk({K,V},N,D,S,A) -> choose(K,V,N,D,S,A);
            walk(X,_,_,_,A) -> X ++ A.
            choose(K,V,N,D,S,A) ->
                Used=S#ctx.used,
                case sets:is_element(K,Used) of
                    true -> fail(N,{"seen",[K]});
                    false ->
                        X=lists:reverse(walk(V,N,D,S,[])),
                        D1=dict:store(extra,X,D),
                        S1=S#ctx{used=sets:add_element(K,Used)},
                        case dict:find(K,D) of
                            {ok,F} ->
                                Y=if is_function(F) -> F(X,N,S1#ctx.target); is_list(F) -> F end,
                                walk(Y,N,D1,S1,A);
                            error ->
                                warn(N,S1#ctx.owner,"unknown",[K]),
                                "?"
                        end
                end.
            fail(N,R) -> throw({N,R}).
            warn(N,Pid,Msg,Args) -> Pid ! {N,Msg,Args}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "join_paths.erl"));
        var render = Body("render");
        var select = Body("choose");
        if (render.Count(i => Opcode(i) == TestArity) != 2 || render.Count(i => Opcode(i) == TrimFrame) != 1
            || Value(Items(render.First(i => Opcode(i) == Allocate), "Operands").First()) != 6
            || select.Count(i => Opcode(i) == IsTaggedTuple) != 1 || select.Count(i => Opcode(i) == CallFunTyped) != 1
            || Value(Items(select.First(i => Opcode(i) == Allocate), "Operands").First()) != 6)
        {
            throw new InvalidOperationException(WrongJoinedPaths);
        }

        var changed = source.Replace("begin_path/5]", "begin_path/5,choose/6]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "join_paths.erl"));
        if (!Body("choose").Any(i => Opcode(i) == BadRecord))
        {
            throw new InvalidOperationException(WrongJoinedPaths);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackTable = "Share validated fields and batch the entries while preserving open error inputs.";

    private static void VerifyCallbackTable()
    {
        const string source = """
            -module(callback_table).
            -export([make/1,run/2]).
            -record(data,{key,value}).
            make(R) ->
                (if R#data.key =:= [] -> []; true -> [{name, atom_to_list(R#data.key)}] end
                 ++ [{one,fun early/1},{item,R#data.value},{two,fun late/1},{three,fun final/1}]).
            early(X) -> {a,X}.
            late(X) -> {b,X}.
            final(X) -> {c,X}.
            run(N,X) ->
                case catch convert(N,X) of
                    {invalid,At,Why} -> {At,Why};
                    Other -> Other
                end.
            convert(N,zero) -> reject(N,empty);
            convert(N,one) -> reject(N,missing);
            convert(N,{bad,V}) -> reject(N,{reason,V});
            convert(N,other) -> reject(N,{"other",[N]}).
            reject(N,empty) -> reject(N,{"empty",[]});
            reject(N,missing) -> reject(N,{"missing",[]});
            reject(N,{reason,S}) -> reject(N,{"invalid",[lists:reverse(S)]});
            reject(N,D) -> throw({invalid,N,D}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_table.erl"));
        var make = Body("make");
        var reject = Body("reject");
        if (make.Count(i => Opcode(i) == IsTaggedTuple) != 1 || make.Count(i => Opcode(i) == MakeFun) != 3
            || make.Count(i => Opcode(i) == TestHeap) != 2 || reject.Count(i => Opcode(i) == ExactEqualTest) != 1
            || reject.Count(i => Opcode(i) == TailLocalCall) != 2 || reject.Count(i => Opcode(i) == IsTuple) != 1)
        {
            throw new InvalidOperationException(WrongCallbackTable);
        }

        var changed = source.Replace("run/2]", "run/2,reject/2]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "callback_table.erl"));
        if (Body("reject").Count(i => Opcode(i) == ExactEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongCallbackTable);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedStream = "Share guarded pair heads and retain the second tuple across the consumer.";

    private static void VerifyTaggedStream()
    {
        const string source = """
            -module(tagged_stream).
            -export([check/1,convert/4,chain/5]).
            -record(row,{line,id,data}).
            check([{K,D}|T]) when is_atom(K),is_list(D) -> check(T);
            check([{K,D}|T]) when is_atom(K),is_function(D,2) -> check(T);
            check([X|_]) -> report(invalid,[X,7]),exit(wrong);
            check([]) -> ok.
            report(Tag,Details) -> put(Tag,Details).
            convert([#row{line=N,data=V}=R|T],Defs,Env,Where) ->
                [R#row{data=change(V,N,Defs,Env,Where)}|convert(T,Defs,Env,Where)];
            convert([X|T],Defs,Env,Where) -> [X|convert(T,Defs,Env,Where)];
            convert([],_,_,_) -> [].
            change(V,N,D,E,W) -> [V,N,D,E,W].
            chain(S,L,D,E,A) ->
                {Key,S1,L1}=head(S,L),
                {Item,S2,L2}=read(S1,L1),
                A1=merge(Key,Item,L,D,E,A),
                end_stream(S2,L2,D,E,A1).
            head([K|T],L) -> {K,T,L+1}.
            read(T,L) -> get({T,L}).
            merge(K,I,L,D,E,A) -> [K,I,L,D,E|A].
            end_stream(S,L,D,E,A) -> {S,L,D,E,A}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_stream.erl"));
        var check = Body("check");
        var convert = Body("convert");
        var chain = Body("chain");
        if (check.Count(i => Opcode(i) == GetList) != 1 || check.Count(i => Opcode(i) == TestArity) != 1
            || check.Count(i => Opcode(i) == IsFunctionWithArity) != 1 || convert.Count(i => Opcode(i) == TrimFrame) != 1
            || Value(Items(convert.First(i => Opcode(i) == Allocate), "Operands").First()) != 5
            || chain.Count(i => Opcode(i) == TestArity) != 1 || chain.Count(i => Opcode(i) == TrimFrame) != 1
            || Value(Items(chain.First(i => Opcode(i) == Allocate), "Operands").First()) != 6)
        {
            throw new InvalidOperationException(WrongTaggedStream);
        }

        var changed = source.Replace("{K,T,L+1}", "get({K,T,L})", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "tagged_stream.erl"));
        if (Body("chain").Count(i => Opcode(i) == TestArity) != 2)
        {
            throw new InvalidOperationException(WrongTaggedStream);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongResultFlows = "Keep only the live context across a wrapped catch and recycle the last argument slots.";

    private static void VerifyResultFlows()
    {
        const string source = """
            -module(result_flows).
            -export([outer/5,inner/2,combine/3,prepare/3]).
            -record(ctx,{key,opts}).
            outer(A,B,C,D,E) ->
                case catch {ok,work(A,B,C,D,E)} of
                    {ok,V} -> lists:reverse(V);
                    {'EXIT',R} -> exit(R);
                    {err,L,Reason} ->
                        note(L,E,Reason),
                        exit(failure);
                    Other -> throw(Other)
                end.
            inner(S,N) ->
                case catch {ok,step(S,[],N,0)} of
                    {ok,V} -> V;
                    {'EXIT',R} -> exit(R);
                    short -> fail(N,eof);
                    Other -> throw(Other)
                end.
            work(A,B,C,D,E) -> put(args,{B,C,D,E}),A().
            step(S,A,N,D) -> put(state,{A,N,D}),S().
            note(A,B,C) -> put(note,{A,B,C}).
            fail(A,B) -> {error,A,B}.
            combine(A,B,C) -> before(A,B,C) ++ " " ++ after_call(A,B,C).
            before(A,B,C) -> [A,B,C].
            after_call(A,B,C) -> [C,B,A].
            prepare(S,C,Where) ->
                Data=dict:from_list(lists:reverse(C#ctx.opts)),
                consume(S,Data,C,Where).
            consume(S,D,C,W) -> {S,D,C,W}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "result_flows.erl"));
        var outer = Body("outer");
        var inner = Body("inner");
        var combine = Body("combine");
        var prepare = Body("prepare");
        if (Value(Items(outer.First(i => Opcode(i) == Allocate), "Operands").First()) != 2
            || Value(Items(inner.First(i => Opcode(i) == Allocate), "Operands").First()) != 2
            || !inner.Any(i => Opcode(i) == SelectValue) || !outer.Any(i => Opcode(i) == SelectTupleArity)
            || Value(Items(combine.Single(i => Opcode(i) == TrimFrame), "Operands").First()) != 2
            || prepare.Count(i => Opcode(i) == BadRecord) != 1
            || Value(Items(prepare.First(i => Opcode(i) == Move), "Operands").First()) != 2)
        {
            throw new InvalidOperationException(WrongResultFlows);
        }

        var changed = source.Replace("note(L,E,Reason)", "note(L,{B,E},Reason)", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "result_flows.erl"));
        if (Value(Items(Body("outer").First(i => Opcode(i) == Allocate), "Operands").First()) < 3)
        {
            throw new InvalidOperationException(WrongResultFlows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedCursor = "Retain the unconsumed tail on a second-key miss and type only closed integer counters.";

    private static void VerifyNestedCursor()
    {
        const string source = """
            -module(nested_cursor).
            -export([decode/2,body/2,walk/5]).
            decode(S,L) -> walk(S,L,unused,none,[]).
            walk([33,33|T],L,D,S,A) -> walk(T,L,D,S,[33|A]);
            walk([33,40|T],L,D,S,A) -> walk(T,L,D,S,[40|A]);
            walk([33,41|T],L,D,S,A) -> walk(T,L,D,S,[41|A]);
            walk([40,33|T],L,D,S,A) -> finish(T,L,D,S,A);
            walk([10=C|T],L,D,S,A) -> walk(T,L+1,D,S,[C|A]);
            walk([C|T],L,D,S,A) -> walk(T,L,D,S,[C|A]);
            walk([],_,_,_,A) -> A.
            finish(T,L,D,S,A) -> {T,L,D,S,A}.
            body(T,L) -> scan(T,[],L,0).
            scan([33,33|T],A,L,N) -> scan(T,[33,33|A],L,N);
            scan([33,41|T],A,L,N) -> scan(T,[41,33|A],L,N);
            scan([33,40|T],A,L,N) -> scan(T,[40,33|A],L,N);
            scan([40,33|T],A,L,N) -> scan(T,[33,40|A],L,N+1);
            scan([41|T],A,L,0) -> {lists:reverse(A),T,L};
            scan([41|T],A,L,N) -> scan(T,[41|A],L,N-1);
            scan([10=C|T],A,L,N) -> scan(T,[C|A],L+1,N);
            scan([C|T],A,L,N) -> scan(T,[C|A],L,N);
            scan([],_,_,_) -> throw(short).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "nested_cursor.erl"));
        var walk = Body("walk");
        var scan = Body("scan");
        if (walk.Count(i => Opcode(i) == SelectValue) != 2 || scan.Count(i => Opcode(i) == SelectValue) != 2
            || walk.Count(i => Opcode(i) == GetList) != 3 || scan.Count(i => Opcode(i) == GetList) != 3
            || scan.Count(i => Opcode(i) == Allocate) != 1 || walk.Any(i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongNestedCursor);
        }

        var changed = source.Replace("walk([33,41|T],L,D,S,A) ->", "walk([33,41|T],L,D,S,A) when is_pid(L) ->", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(changed, "nested_cursor.erl"));
        if (Body("walk").All(i => Opcode(i) != IsPid))
        {
            throw new InvalidOperationException(WrongNestedCursor);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongScanNames = "Coalesce disjoint numeric guard paths and retain the whole input on unconsumed cursor edges.";

    private static void VerifyScanNames()
    {
        const string source = """
            -module(scan_names).
            -export([read/2,tail/3,skip/3]).
            read(S,N) -> first(S,[],N).
            first([C|S],A,N) when C>=97,C=<122 -> tail(S,[C|A],N);
            first([C|S],A,N) when C>=65,C=<90 -> tail(S,[C|A],N);
            first([C|S],A,N) when C>=192,C=<255,C=/=215,C=/=247 -> tail(S,[C|A],N);
            first([95|S],A,N) -> tail(S,[95|A],N);
            first([63|S],A,N) -> tail(S,[63|A],N);
            first([32|_],_,N) -> reject(N,bad);
            first([9|_],_,N) -> reject(N,bad);
            first([10|_],_,N) -> reject(N,bad);
            first([C|_],A,N) -> reject(N,{bad,[C|A]});
            first([],_,N) -> reject(N,bad).
            tail([C|S],A,N) when C>=97,C=<122 -> tail(S,[C|A],N);
            tail([C|S],A,N) when C>=65,C=<90 -> tail(S,[C|A],N);
            tail([C|S],A,N) when C>=48,C=<57 -> tail(S,[C|A],N);
            tail([C|S],A,N) when C>=192,C=<255,C=/=215,C=/=247 -> tail(S,[C|A],N);
            tail([95|S],A,N) -> tail(S,[95|A],N);
            tail([32|S],A,N) -> skip(S,A,N);
            tail([9|S],A,N) -> skip(S,A,N);
            tail([10|S],A,N) -> skip(S,A,N+1);
            tail([125|_]=S,A,N) -> done(S,A,N);
            tail([C|_],A,N) -> reject(N,{bad,[C|A]});
            tail([],_,N) -> reject(N,short).
            skip([32|S],A,N) -> skip(S,A,N);
            skip([9|S],A,N) -> skip(S,A,N);
            skip([10|S],A,N) -> skip(S,A,N+1);
            skip([_|_]=S,A,N) -> done(S,A,N);
            skip([],_,N) -> reject(N,short).
            done(S,A,N) -> {N,A,S}.
            reject(N,R) -> throw({N,R}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "scan_names.erl"));
        var first = Body("first");
        var tail = Body("tail");
        var skip = Body("skip");
        if (first.Count(i => Opcode(i) == SelectValue) != 2 || tail.Count(i => Opcode(i) == SelectValue) != 2
            || skip.Count(i => Opcode(i) == SelectValue) != 1 || first.Count(i => Opcode(i) == PutList) != 2
            || tail.Count(i => Opcode(i) == PutList) != 3 || skip.Any(i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongScanNames);
        }

        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var entries = Items(table, "Entries").ToArray();
        CheckJoinedLimit(first, 90);
        CheckJoinedLimit(tail, 57);

        void CheckJoinedLimit(object[] instructions, long expected)
        {
            var register = Items(instructions.Last(i => Opcode(i) == IsGreaterOrEqual
                && Value(Items(i, "Operands").Last()) == 192), "Operands").ElementAt(1);
            if (Property(register, "TypeIndex") is not int index
                || entries[index].GetType().GetProperty("Minimum")!.GetValue(entries[index]) is not long actual || actual != expected)
            {
                throw new InvalidOperationException(WrongScanNames);
            }
        }

        var open = source.Replace("read/2,", "read/2,first/3,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(open, "scan_names.erl"));
        if (Body("first").Count(i => Opcode(i) == PutList) < 3)
        {
            throw new InvalidOperationException(WrongScanNames);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStateDispatch = "Retain distinct record update and callback failure edges across state dispatch.";

    private static void VerifyStateDispatch()
    {
        const string source = """
            -module(event_state).
            -export([ask/3,notice/2,respond/2,respond/3]).
            -record(ctx,{m,addr,renew,forward,old,id,data,server}).
            ask(id,_,#ctx{id=P}=C) -> {reply,P,C};
            ask(stop,_,C) -> {stop,normal,ok,C};
            ask({again,{E,_,P,_}},_,#ctx{id=P}=C) -> {reply,wrap(E),C};
            ask({again,{_,_,_,Msg}},_,#ctx{m=M,data=D}=C) ->
                note(retry,run,[]),
                {R,S}=M:respond(Msg,D),
                {reply,R,C#ctx{data=S}};
            ask(Msg,_,#ctx{old=true,m=M,data=D}=C) ->
                {R,S}=M:respond(Msg,D),
                {reply,R,C#ctx{data=S}};
            ask(Msg,From,#ctx{m=M,data=D}=C) ->
                case M:respond(Msg,From,D) of
                    {reply,R,S} -> {reply,R,C#ctx{data=S}};
                    {noreply,S} -> {noreply,C#ctx{data=S}};
                    {stop,R,S} -> {stop,normal,R,C#ctx{data=S}}
                end.
            notice({lost,P,R},#ctx{renew=true,id=P,addr=A}=C) ->
                note(lost,retry,[R,A]),
                case renew(C) of
                    {ok,Next,S} ->
                        link(Next),
                        put(next,Next),
                        {noreply,C#ctx{id=Next,data=S}};
                    Error ->
                        note(fail,reason,[Error]),
                        {stop,normal,C}
                end;
            notice({lost,P,R},#ctx{renew=false,id=P}=C) ->
                note(closed,reason,[R]),
                {stop,normal,C};
            notice({lost,P,R},#ctx{server=P}=C) ->
                {stop,{shutdown,R},C};
            notice(Msg,#ctx{forward=true,m=M,data=D}=C) ->
                case M:respond(Msg,D) of
                    {noreply,S} -> {noreply,C#ctx{data=S}};
                    {stop,S} -> {stop,normal,C#ctx{data=S}}
                end;
            notice(_,#ctx{}=C) -> {noreply,C}.
            renew(#ctx{data=D}) -> get(D).
            wrap({bad,_}=T) -> T;
            wrap(E) -> {bad,E}.
            note(A,B,C) -> put(log,{A,B,C}).
            respond(broken,_) -> bad;
            respond(M,D) -> {M,{M,D}}.
            respond(stop2,F,D) -> {stop,F,D};
            respond(M,F,D) -> {M,F,{M,D}}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "event_state.erl"));
        var ask = Body("ask");
        var notice = Body("notice");
        if (ask.Count(i => Opcode(i) == UpdateRecord) != 5
            || !ask.Zip(ask.Skip(1)).Any(pair => Opcode(pair.First) == TestArity && Opcode(pair.Second) == GetTupleElement
                && Value(Items(pair.First, "Operands").Last()) == 4)
            || ask.Count(i => Opcode(i) == BadMatch) != 2
            || ask.Count(i => Opcode(i) == CaseEnd) != 1
            || ask.Count(i => Opcode(i) == TrimFrame) != 1
            || notice.Count(i => Opcode(i) == UpdateRecord) != 3
            || notice.Count(i => Opcode(i) == TrimFrame) != 1
            || notice.Count(i => Opcode(i) == CaseEnd) != 1)
        {
            throw new InvalidOperationException(WrongStateDispatch);
        }

        var guarded = source.Replace("ask(id,_,#ctx{id=P}=C) ->", "ask(id,_,#ctx{id=P}=C) when is_pid(P) ->", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(guarded, "event_state.erl"));
        if (!Body("ask").Any(i => Opcode(i) == IsPid))
        {
            throw new InvalidOperationException(WrongStateDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedInit = "Separate the protected dynamic call from result validation and reuse the expired handler slot.";

    private static void VerifyCheckedInit()
    {
        const string source = """
            -module(checked_init).
            -export([start/1,build/3]).
            -record(ctx,{m,key,addr,arg,pid,state,server}).
            start(#ctx{m=M,key=Key,addr=A,arg=Input}=C) ->
                process_flag(trap_exit,true),
                setup(),
                put(ready,false),
                try M:build(Key,A,Input) of
                    {ok,P,S} when is_pid(P) ->
                        link(P),
                        put(child,P),
                        Server=whereis(init_server),
                        link(Server),
                        save(Key,A,M,self()),
                        {done,C#ctx{pid=P,state=S,server=Server}};
                    {err,R} -> {stop,{failure,R}}
                catch
                    Class:R when Class /= error -> {stop,{failure,R}}
                end.
            setup() -> put(ready,true).
            save(K,A,M,P) -> put(saved,{K,A,M,P}).
            build(_,_,raise) -> error(problem);
            build(_,_,quit) -> exit(closed);
            build(_,_,V) -> V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_init.erl"));
        var body = Body("start");
        if (Value(Items(body.First(i => Opcode(i) == Allocate), "Operands").First()) != 7
            || body.Count(i => Opcode(i) == TrimFrame) != 1
            || body.Count(i => Opcode(i) == TryCaseEnd) != 1
            || body.Count(i => Opcode(i) == Raise) != 1
            || body.Count(i => Opcode(i) == UpdateRecord) != 1
            || !body.Any(i => Opcode(i) == TryEnd)
            || Array.FindIndex(body, i => Opcode(i) == TryEnd) >= Array.FindIndex(body, i => Opcode(i) == IsPid))
        {
            throw new InvalidOperationException(WrongCheckedInit);
        }

        var different = source.Replace("is_pid(P)", "is_atom(P)", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(different, "checked_init.erl"));
        if (Body("start").Any(i => Opcode(i) == IsPid))
        {
            throw new InvalidOperationException(WrongCheckedInit);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongLookupResult = "Reuse dead input slots for the record and guarded reply without losing the case failure value.";

    private static void VerifyLookupResult()
    {
        const string source = """
            -module(lookup_result).
            -export([check/4,find/3]).
            -record(ctx,{key,name,address,data,enabled=true}).
            check(Address,Data,Key,Options) ->
                #ctx{name=Name} = C = make(Options,#ctx{key=Key,address=Address,data=Data}),
                case ?MODULE:find(Name,Address,Key) of
                    {found,_}=Hit when C#ctx.enabled ->
                        note(kept,match,[]),
                        Hit;
                    {found,V} when not C#ctx.enabled ->
                        {error,{duplicate,V}};
                    false ->
                        next(C)
                end.
            make({Name,Enabled},C) -> C#ctx{name=Name,enabled=Enabled}.
            note(A,B,C) -> put(log,{A,B,C}).
            next(C) -> {new,C}.
            find(Name,Address,Key) -> get({Name,Address,Key}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "lookup_result.erl"));
        var check = Body("check");
        if (Value(Items(check.First(i => Opcode(i) == AllocateHeap), "Operands").First()) != 2
            || check.Count(i => Opcode(i) == TrimFrame) != 1
            || check.Count(i => Opcode(i) == CaseEnd) != 1
            || check.Count(i => Opcode(i) == SelectValue) != 1)
        {
            throw new InvalidOperationException(WrongLookupResult);
        }

        var unknown = source.Replace("C#ctx{name=Name,enabled=Enabled}", "get({Name,Enabled,C})", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(unknown, "lookup_result.erl"));
        if (Body("check").Count(i => Opcode(i) == IsTaggedTuple) < 2)
        {
            throw new InvalidOperationException(WrongLookupResult);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRecordExit = "Keep the record across effects and release the last projection into its dead input.";

    private static void VerifyRecordExit()
    {
        const string source = """
            -module(record_exit).
            -export([close/2,run/1]).
            -record(ctx,{m,a,b}).
            run(#ctx{}=C) -> invoke(C).
            invoke(#ctx{m=M,a=A,b=B}) -> M:append(A,B).
            close(done,#ctx{m=M,a=A,b=B}) ->
                mark(self()),
                keep(A),
                M:append(A,B);
            close(_,#ctx{}) -> ok.
            mark(P) -> put(last,P).
            keep(V) -> put(value,V).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "record_exit.erl"));
        var close = Body("close");
        var invoke = Body("invoke");
        if (invoke.Count(i => Opcode(i) == Swap) != 2
            || invoke.Count(i => Opcode(i) == TailDynamicApply) != 1
            || Value(Items(invoke.First(i => Opcode(i) == Allocate), "Operands").First()) != 0
            || Value(Items(close.First(i => Opcode(i) == Allocate), "Operands").First()) != 2
            || close.Count(i => Opcode(i) == IsTaggedTuple) != 2)
        {
            throw new InvalidOperationException(WrongRecordExit);
        }

        var escaped = source.Replace("run/1]", "run/1,invoke/1]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "record_exit.erl"));
        if (Body("invoke").All(i => Opcode(i) != IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongRecordExit);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedChoices = "Release dead try arguments per edge and keep unmatched replies outside the catch.";

    private static void VerifyProtectedChoices()
    {
        const string source = """
            -module(protected_choices).
            -export([ask/3,open/1,strip/2]).
            ask(P,M,T) ->
                try gen_server:call(P,M,T) of
                    V -> done(P,V,T)
                catch
                    exit:R -> {failed,{closed,P,strip(P,R)}}
                end.
            done(_,V,_) -> {done,V}.
            open(Opts) ->
                try proplists:get_value(reply,Opts,none) of
                    {pass,_} = X -> X;
                    {fail,R} -> {fail,clean(R)}
                catch
                    exit:R ->
                        mark(a,b,[R]),
                        {fail,{closed,R}}
                end.
            strip(P,{R,{gen_server,call,_}}) -> strip(P,R);
            strip(P,timeout) ->
                mark(t,delay,[P]),
                put(P,late),
                expired;
            strip(_,R) -> clean(R).
            clean({wrapper,V}) -> V;
            clean(V) -> V.
            mark(A,B,C) -> put(last,{A,B,C}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_choices.erl"));
        var ask = Body("ask");
        var open = Body("open");
        if (ask.Count(i => Opcode(i) == TrimFrame) != 1
            || ask.Zip(ask.Skip(1)).Any(pair => Opcode(pair.First) == Line && Opcode(pair.Second) == TailLocalCallWithFrame)
            || open.Count(i => Opcode(i) == TryCaseEnd) != 1
            || open.Count(i => Opcode(i) == SelectValue) != 1
            || Value(Items(open.First(i => Opcode(i) == Allocate), "Operands").First()) != 1
            || Body("strip").Count(i => Opcode(i) == TrimFrame) != 1)
        {
            throw new InvalidOperationException(WrongProtectedChoices);
        }

        var observed = source.Replace("closed,P,strip(P,R)", "closed,P,strip(P,R),M", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(observed, "protected_choices.erl"));
        if (Value(Items(Body("ask").First(i => Opcode(i) == Allocate), "Operands").First()) < 4)
        {
            throw new InvalidOperationException(WrongProtectedChoices);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSignalChoices = "Preserve forwarded monitor identities and clear only the completed branch.";

    private static void VerifySignalChoices()
    {
        const string source = """
            -module(signal_choices).
            -export([run/3]).
            run(F,T,S) ->
                Ref = monitor(process,self()),
                Child = spawn_link(fun() ->
                    calendar:local_time(),
                    put(flag,S),
                    exit({Ref,F()})
                end),
                await(Child, Ref, T, missed).
            await(P,R,T,Why) ->
                receive
                    {'EXIT',P,Reply} ->
                        infinity == T orelse demonitor(R,[flush]),
                        finish(R,Reply,Why);
                    {'DOWN',R,process,_,_} ->
                        abandon(P,R,closed)
                after T ->
                    demonitor(R,[flush]),
                    abandon(P,R,late)
                end.
            abandon(P,R,Why) ->
                exit(P,kill),
                await(P,R,infinity,Why).
            finish(Ref,{Ref,V},_Unused) -> V;
            finish(_,T,missed) -> {other,T};
            finish(_,_,Why) -> {other,Why}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "signal_choices.erl"));
        var receive = Body("await");
        if (Body("run").Count(i => Opcode(i) == ReceiveMarkerReserve) != 1
            || Body("run").Count(i => Opcode(i) == ReceiveMarkerBind) != 1
            || receive.Count(i => Opcode(i) == ReceiveMarkerClear) != 2
            || receive.Any(i => Opcode(i) == ReceiveMarkerUse)
            || receive.Count(i => Opcode(i) == WaitTimeout) != 1
            || Body("-run/3-fun-0-").Count(i => Opcode(i) == TrimFrame) != 2
            || Body("finish").Count(i => Opcode(i) == ExactEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongSignalChoices);
        }

        var escaped = source.Replace("run/3]", "run/3,await/4]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "signal_choices.erl"));
        if (Body("await").Count(i => Opcode(i) == ReceiveMarkerClear) == 2)
        {
            throw new InvalidOperationException(WrongSignalChoices);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongOptionRows = "Check the target after selecting the key and keep constant guards outside call frames.";

    private static void VerifyOptionRows()
    {
        const string source = """
            -module(option_rows).
            -export([set/2,read/2]).
            -record(item,{first,second,third}).
            set({one,X},R) -> R#item{first=X};
            set({two,X},R) -> R#item{second=X};
            set({three,X},R) -> R#item{third=X}.
            read(F,A) ->
                case get(quiet) of
                    true when not false -> ok;
                    _ -> apply(lists,F,A)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "option_rows.erl"));
        var set = Body("set");
        var read = Body("read");
        if (set.Concat(read).Any(i => Opcode(i) is Allocate or AllocateHeap)
            || set.Count(i => Opcode(i) == SelectValue) != 1
            || set.Count(i => Opcode(i) == UpdateRecord) != 3
            || set.Count(i => Opcode(i) == BadRecord) != 3
            || read.Count(i => Opcode(i) == ExactEqualTest) != 1)
        {
            throw new InvalidOperationException(WrongOptionRows);
        }

        var repeated = source.Replace("set({two,X},R)", "set({two,X},X)", StringComparison.Ordinal)
            .Replace("R#item{second=X}", "X#item{second=X}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(repeated, "option_rows.erl"));
        if (Body("set").All(i => Opcode(i) != ExactEqualTest))
        {
            throw new InvalidOperationException(WrongOptionRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedUpdates = "Reclaim the tuple register only when the fallback ignores the message.";

    private static void VerifyTaggedUpdates()
    {
        const string source = """
            -module(tagged_updates).
            -export([note/2,change/2]).
            note({add,K,_},State) ->
                erlang:put(key,{atom_to_binary(K,utf8),K}),
                erlang:put(K,{seen,node()}),
                store(K,State),
                {ok,State};
            note({drop,K,_},State) ->
                erlang:put(key,atom_to_binary(K,utf8)),
                erlang:put(last,[{{item,K},[],[true]}]),
                {ok,State};
            note(_,State) -> {ok,State}.
            store(K,V) -> erlang:put(value,{K,V}).
            change({add,K},State) when K /= node() ->
                store(K,State),
                {ok,State};
            change({add,K,Items},State) ->
                erlang:put(key,[{Item,K} || Item <- Items]),
                {ok,case node() of K -> sets:union(State,sets:from_list(Items)); _ -> State end};
            change({drop,K,Items},State) ->
                erlang:put(key,[{{item,K},[list_to_tuple([any,false|[{v,I} || I <- Items]])],[true]}]),
                {ok,case node() of K -> sets:subtract(State,sets:from_list(Items)); _ -> State end};
            change(_,State) -> {ok,State}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_updates.erl"));
        var note = Body("note");
        var change = Body("change");
        if (note.Count(i => Opcode(i) == TrimFrame) != 2
            || change.Count(i => Opcode(i) == TrimFrame) != 4
            || change.Any(i => Opcode(i) == AllocateHeap)
            || change.Count(i => Opcode(i) == SelectTupleArity) != 1)
        {
            throw new InvalidOperationException(WrongTaggedUpdates);
        }

        var fallback = source.Replace("note(_,State) -> {ok,State}", "note(M,_) -> {ok,M}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(fallback, "tagged_updates.erl"));
        if (Body("note").Count(i => Opcode(i) == TrimFrame) == 2)
        {
            throw new InvalidOperationException(WrongTaggedUpdates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCountedTails = "Trim counted cons tails and restore binary aliases before each variable sized read.";

    private static void VerifyCountedTails()
    {
        const string source = """
            -module(counted_tails).
            -export([parts/2,read/2,probe/1]).
            read(B,N) -> scan(input(B),limit(N)).
            input(<<_:1/binary,B/binary>>) -> B;
            input(_) -> false.
            finish(Data) -> parts(Data,<<";">>).
            limit(N) when is_integer(N) -> N;
            limit(_) -> all.
            scan(_,0) -> false;
            scan(<<42:16,0:1,_:7,L:16,_/binary>>=B,_) when L >= 5 ->
                case B of
                    <<Chunk:L/binary,_/binary>> ->
                        <<_:5/binary,Data/binary>> = Chunk,
                        finish(Data);
                    _ -> false
                end;
            scan(<<_:24,L:16,_/binary>>=B,N) when L >= 5 ->
                Pad = (4 - (L rem 4)) rem 4,
                case B of
                    <<_:L/binary,_:Pad/binary,T/binary>> ->
                        scan(T,if N == all -> N; true -> N-1 end);
                    _ -> false
                end;
            scan(_,_) -> false.
            probe(B) -> take(2,B,ok).
            take(0,B,_) -> [B];
            take(N,B,P) ->
                [H|T] = produce(B,P),
                [H | case T of [] -> []; [R] -> take(N-1,R,P) end].
            produce(B,_) -> B.
            parts(B,P) -> loop(3,B,P).
            loop(0,B,_) -> [B];
            loop(N,B,P) ->
                [H|T] = binary:split(B,P),
                [H | case T of
                    [] -> T;
                    [R] -> loop(N-1,R,P)
                end].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "counted_tails.erl"));
        var scan = Body("scan");
        var loop = Body("loop");
        if (loop.Count(i => Opcode(i) == TrimFrame) != 1
            || Value(Items(Body("take").Single(i => Opcode(i) == TrimFrame), "Operands").First()) != 1
            || Value(Items(loop.Single(i => Opcode(i) == TrimFrame), "Operands").First()) != 2
            || !loop.Any(i => Opcode(i) == CaseEnd) || !loop.Any(i => Opcode(i) == BadMatch)
            || scan.Any(i => Opcode(i) is Allocate or AllocateHeap)
            || scan.Count(i => Opcode(i) == SetBinaryPosition) != 3
            || scan.Count(i => Opcode(i) == SkipBinaryBits) != 2)
        {
            throw new InvalidOperationException(WrongCountedTails);
        }

        var escaped = source.Replace("probe/1]", "probe/1,scan/2]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "counted_tails.erl"));
        if (Body("scan").Count(i => Opcode(i) == SkipBinaryBits) == 2)
        {
            throw new InvalidOperationException(WrongCountedTails);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCheckedCarriers = "Use checked carriers only on proven edges and trim the dead arguments before the consumer.";

    private static void VerifyCheckedCarriers()
    {
        const string source = """
            -module(checked_carrier).
            -export([go/2]).
            go(R,Opts) ->
                {_,Bin} = Info = proplists:get_value(info,R),
                S = pair(read(Bin),search(Opts)),
                V = choose(find(S,Opts),S,Opts,Info),
                send(V,R,mode(Opts)).
            read(B) -> B.
            search(O) -> maps:get(flag,O,no).
            pair(B,F) -> {B,F}.
            find(_,O) -> maps:get(hit,O,false).
            mode(O) -> maps:get(mode,O,none).
            send(V,R,M) -> {V,R,M}.
            choose(false,_,#{policy:=reject},_) -> false;
            choose(false,_,#{policy:=here},_) -> node();
            choose(false,S,#{policy:={M,F,A}},Info) ->
                {Name,Bin}=Info,
                apply(M,F,[S,Name,Bin|A]);
            choose(false,S,_,Info) ->
                {Name,Bin}=Info,
                finish(S,Name,Bin);
            choose(Node,_,_,_) -> Node.
            finish(A,B,C) -> {A,B,C}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_carrier.erl"));
        var go = Body("go");
        var choose = Body("choose");
        if (!go.Zip(go.Skip(1)).Any(pair => Opcode(pair.First) == TrimFrame && Opcode(pair.Second) == LocalCall)
            || go.Count(i => Opcode(i) == Swap) != 1
            || choose.Any(i => Opcode(i) is Allocate or AllocateHeap)
            || choose.Count(i => Opcode(i) == TestArity) != 1)
        {
            throw new InvalidOperationException(WrongCheckedCarriers);
        }

        var escaped = source.Replace("go/2]", "go/2,choose/4]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(escaped, "checked_carrier.erl"));
        if (Body("choose").All(i => Opcode(i) != BadMatch))
        {
            throw new InvalidOperationException(WrongCheckedCarriers);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDelayedInputProducts = "Keep a converted head and its source across recursion and defer construction until return.";

    private static void VerifyDelayedInputProducts()
    {
        const string source = """
            -module(delayed_input).
            -export([prepare/1,values/1]).
            prepare([]) ->
                ok = probe:init(),
                probe:write([{atom_to_binary(K,utf8), K} || K <- [node()|nodes()]]),
                {ok,probe:done()}.
            values(L) ->
                [{atom_to_binary(K,utf8), K} || K <- L].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "delayed_input.erl"));
        var prepare = Body("prepare");
        var loop = Body("-values/1-lc$^0/1-0-");
        if (!loop.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 2)
            || !loop.Any(i => Opcode(i) == Swap)
            || !prepare.Zip(prepare.Skip(1)).Any(pair => Opcode(pair.First) == TrimFrame && Opcode(pair.Second) == Line)
            || prepare.Any(i => Opcode(i) == ExactNotEqualTest))
        {
            throw new InvalidOperationException(WrongDelayedInputProducts);
        }

        var dependent = source.Replace("{atom_to_binary(K,utf8), K}", "{atom_to_binary(K,utf8), node()}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(dependent, "delayed_input.erl"));
        if (Body("-values/1-lc$^0/1-0-").All(i => Opcode(i) != BifZero))
        {
            throw new InvalidOperationException(WrongDelayedInputProducts);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongListApplyAlternatives = "Tuple dispatch and list lookup must retain the live item only across the predicate.";

    private static void VerifyListApplyAlternatives()
    {
        const string source = """
            -module(argument_routes).
            -export([relay/3,select/2]).
            relay(false, _, _) -> ignored;
            relay(Node, Item, {M,F,A}) ->
                apply(M,F,[Node,service,run,[Item]|A]);
            relay(Node, Item, Opts) ->
                spawn_opt(Node,service,run,[Item],Opts).
            select([Key,_,_,Value],#{allow := Keys}) ->
                lists:member(Key,Keys) andalso resolve(Value);
            select([_,_,_,Value],_) ->
                resolve(Value);
            select(_,_) -> false.
            resolve(X) -> {ok,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "argument_routes.erl"));
        var relay = Body("relay");
        var select = Body("select");
        if (relay.Any(i => Opcode(i) is Allocate or AllocateHeap)
            || relay.Count(i => Opcode(i) == Swap) != 2
            || select.Count(i => Opcode(i) == IsNonemptyList) != 4
            || !select.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 1))
        {
            throw new InvalidOperationException(WrongListApplyAlternatives);
        }

        var bounded = source.Replace("select/2]", "enter/2]", StringComparison.Ordinal)
            + "\nenter(T,M) -> select(make(T),M).\n"
            + "make(false) -> false; make(T) -> [k,b,c,x|case T of [] -> T; _ -> [] end].";
        code = Code(CodeGeneration.CompileBeamModule(bounded, "argument_routes.erl"));
        var operand = Items(Body("select").Single(i => Opcode(i) == IsNil), "Operands").Last();
        if (operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is not int)
        {
            throw new InvalidOperationException(WrongListApplyAlternatives);
        }

        var nested = source.Replace("[_,_,_,Value]", "[_,_,flag,Value]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(nested, "argument_routes.erl"));
        if (Body("select").Count(i => Opcode(i) == IsNonemptyList) == 4
            && Body("select").Count(i => Opcode(i) == ExactEqualTest) < 2)
        {
            throw new InvalidOperationException(WrongListApplyAlternatives);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCapturedReductions = "List alternatives must reach their reduction and lookup with only live captures.";

    private static void VerifyCapturedReductions()
    {
        const string source = """
            -module(keyed_reduce).
            -export([pick/2,route/3]).
            pick(_, []) -> false;
            pick(_, [V]) -> V;
            pick(K, L) ->
                H = erlang:phash2(K, 4096),
                tl(lists:foldl(fun(V, Acc) ->
                    step(H, [erlang:phash2({K,V},4096)|V], Acc)
                end, false, L)).
            step(X, [A|_]=L, [B|_]) when A =< X, X < B -> L;
            step(X, [A|_], [B|_]=R) when B =< X, X < A -> R;
            step(_, L, R) -> max(L,R).
            route(K, V, _) ->
                case false /= K andalso fetch(V) of
                    [_|_] = Found -> pick(K,Found);
                    _ -> node()
                end.
            fetch(crash) -> error(unwanted);
            fetch(V) -> V.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "keyed_reduce.erl"));
        var pick = Body("pick");
        var route = Body("route");
        if (!pick.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 2)
            || !route.Any(i => Opcode(i) == Allocate && Value(Items(i, "Operands").First()) == 1)
            || !route.Any(i => Opcode(i) == ExactNotEqualTest)
            || Body("step").Count(i => Opcode(i) == IsNonemptyList) != 1
            || !Body("-pick/2-fun-0-").Any(i => Opcode(i) == PutList && Value(Items(i, "Operands").Skip(1).First()) == 1))
        {
            throw new InvalidOperationException(WrongCapturedReductions);
        }

        var open = source.Replace("route/3]", "route/3,step/3]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(open, "keyed_reduce.erl"));
        if (Body("step").Count(i => Opcode(i) == IsNonemptyList) < 2)
        {
            throw new InvalidOperationException(WrongCapturedReductions);
        }

        var dependent = source.Replace("false, L)).", "false, [H|L])).", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(dependent, "keyed_reduce.erl"));
        if (Body("pick").Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 2))
        {
            throw new InvalidOperationException(WrongCapturedReductions);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongVariantContinuations = "Disjoint tuple arities must receive their own frames and exception edges.";

    private static void VerifyVariantContinuations()
    {
        const string source = """
            -module(variant_calls).
            -export([run/3]).
            -record(work,{options,extra}).
            -record(ctx,{name,closed,extra}).
            run(P,{submit,Data},S) ->
                Ref = make_ref(),
                Next = case proplists:get_value(flag,Data#work.options) of
                    true -> yes(Data,P,Ref,S);
                    false -> no(Data,P,Ref,S)
                end,
                reply(P,{id,Ref}),
                finish(Next);
            run(P,close,S) ->
                reply(P,{ok,closed}),
                try unregister(S#ctx.name)
                catch error:badarg -> ok
                end,
                finish(S#ctx{closed=true});
            run(P,{watch,A,_},S) ->
                Next = on(A,S),
                reply(P,ok),
                finish(Next);
            run(P,{clear,A},S) ->
                Next = off(A,S),
                reply(P,ok),
                finish(Next);
            run(P,Unknown,S) ->
                reply(P,{error,{bad,Unknown}}),
                finish(S).
            yes(A,B,C,D) -> {yes,A,B,C,D}.
            no(A,B,C,D) -> {no,A,B,C,D}.
            on(A,S) -> {A,S}.
            off(A,S) -> {S,A}.
            reply(P,V) -> P ! V.
            finish(S) -> S.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "variant_calls.erl"));
        var run = Body("run");
        if (Body("reply").Count(i => Opcode(i) == Line) > 1
            || run.Count(i => Opcode(i) == Allocate) != 4
            || run.Count(i => Opcode(i) == SelectValue) != 2
            || run.Count(i => Opcode(i) == BadRecord) != 3
            || run.Zip(run.Skip(1)).Count(pair => Opcode(pair.First) == Line && Opcode(pair.Second) == BadRecord) != 2
            || !run.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 3))
        {
            throw new InvalidOperationException(WrongVariantContinuations);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReceiveRoutes = "Receive tags share projections until guard failure selects the fallback row.";

    private static void VerifyReceiveRoutes()
    {
        const string source = """
            -module(mail_routes).
            -export([loop/1]).
            -record(ctx,{off,other}).
            loop(S) ->
                receive
                    {sent, quick, _} -> finish(quick(S));
                    {sent, Ref, _} -> finish(resolve(Ref,S));
                    {ask, Sender, _} when S#ctx.off -> Sender ! {self(),closed};
                    {ask, Sender, Q} -> route(Sender,Q,S);
                    {notice,{ready,Key,_}} ->
                        case wanted(Key,S) of
                            true -> finish(add(self(),Key,S));
                            false -> finish(S)
                        end
                end.
            quick(S) -> {fast,S}.
            resolve(R,S) -> {R,S}.
            route(P,Q,S) -> {P,Q,S}.
            wanted(K,_) -> put(checked,K),K =:= hit.
            add(P,K,S) -> {P,K,S}.
            finish(X) -> {finished,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mail_routes.erl"));
        var loop = Body("loop");
        if (Value(Items(loop.First(i => Opcode(i) == Allocate), "Operands").First()) != 2
            || loop.Count(i => Opcode(i) == TrimFrame) != 3
            || !loop.Any(i => Opcode(i) == SelectValue))
        {
            throw new InvalidOperationException(WrongReceiveRoutes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedIdentity = "The unprotected tail must bypass the try frame and preserve the catch continuation.";

    private static void VerifyProtectedIdentity()
    {
        const string source = """
            -module(protected_many).
            -export([go/2,unsafe/2]).
            go(skip,P) -> bind(none,P);
            go(use,P) -> bind(sample_name,P);
            go(Name,P) when is_atom(Name) -> bind(Name,P).
            bind(none=Name,P) -> finish(Name,P);
            bind(Name,P) ->
                try register(Name,self()) of
                    true -> finish(Name,P)
                catch
                    _:_ ->
                        P ! {self(),failed},
                        exit(unavailable)
                end.
            finish(Name,P) -> {Name,P}.
            unsafe(Name,P) ->
                try register(Name,self()) of
                    true -> finish(Name,P)
                catch
                    error:badarg -> P ! {self(),bad}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_many.erl"));
        var bind = Body("bind");
        if (Array.FindIndex(bind, i => Opcode(i) == Allocate) <= Array.FindIndex(bind, i => Opcode(i) == ExactEqualTest)
            || !bind.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 3)
            || !Body("unsafe").Any(i => Opcode(i) == TryEnter))
        {
            throw new InvalidOperationException(WrongProtectedIdentity);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSpawnWaitLifetimes = "A captured argument dies at closure creation and a spawned PID survives the mailbox scan.";

    private static void VerifySpawnWaitLifetimes()
    {
        const string source = """
            -module(capture_wait).
            -export([watch/2,run/1]).
            watch(P,V) ->
                process_flag(trap_exit,true),
                receive after 1 -> ok end,
                group_leader(whereis(user),self()),
                W = spawn_link(fun() -> send(P,V) end),
                receive { 'EXIT', W, _ } -> ok
                after 2000 ->
                    exit(W,kill),
                    put(expired,true),
                    put(seen,false)
                end,
                P ! {finished,job,self()}.
            send(P,V) -> P ! {started,V}.
            run(Name) -> attempt(Name,2).
            attempt(Name,N) when N > 0 ->
                case whereis(Name) of
                    undefined ->
                        Parent = self(),
                        Pid = spawn(fun() -> reply(Name,Parent) end),
                        receive
                            {Pid,ready} -> Pid;
                            {Pid,retry} -> receive after 1 -> attempt(Name,N-1) end
                        end;
                    Other -> Other
                end;
            attempt(_,_) -> throw(exhausted).
            reply(ok_name,Parent) -> Parent ! {self(),ready};
            reply(_,Parent) -> Parent ! {self(),retry}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "capture_wait.erl"));
        var watch = Body("watch");
        var attempt = Body("attempt");
        if (Value(Items(watch.First(i => Opcode(i) == Allocate), "Operands").First()) != 2
            || watch.Count(i => Opcode(i) == InitYRegisters) != 2
            || !attempt.Any(i => Opcode(i) == SelectValue)
            || attempt.Count(i => Opcode(i) == GetTupleElement) != 2)
        {
            throw new InvalidOperationException(WrongSpawnWaitLifetimes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFieldUseOrder = "Record tests must follow earlier effects and dominate later projections.";

    private static void VerifyFieldUseOrder()
    {
        const string source = """
            -module(field_lifetime).
            -export([run/4,check/2,check_earlier/2]).
            -record(task,{a,b,options}).
            -record(store,{a,b,items,c,d}).
            run(Job,Peer,Ref,St) ->
                Peer ! {started,Ref},
                Order = proplists:get_value(order,Job#task.options,default),
                effect(Job#task.a,Order,Job#task.b,Ref,Job#task.options),
                St#store{items=dict:store(Ref,Peer,St#store.items)}.
            effect(A,O,B,R,L) -> put(saved,{A,O,B,R,L}).
            check(K,S) when is_atom(K) ->
                lists:member(K,S#store.a) orelse
                    check(atom_to_list(K),S);
            check(K,S) ->
                lists:member(lists:reverse(K),S#store.b) orelse
                    compare(lists:reverse(S#store.c),K).
            compare(A,B) -> A =:= B.
            check_earlier(K,S) -> lists:reverse(K),S#store.a.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "field_lifetime.erl"));
        var run = Body("run");
        if (run.Count(i => Opcode(i) == BadRecord) != 2
            || !run.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 3)
            || Body("check").Count(i => Opcode(i) == BadRecord) != 2
            || !Body("check_earlier").Any(i => Opcode(i) == BadRecord))
        {
            throw new InvalidOperationException(WrongFieldUseOrder);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedVariantRows = "Nested tuple columns must be checked before the carrier is consumed.";

    private static void VerifyNestedVariantRows()
    {
        const string source = """
            -module(nested_rows).
            -export([take/1,peek/1,inspect/1,notify/2]).
            -record(data,{a,b,c,d,e}).
            notify(Key,S) ->

                case first(Key,S#data.a) of
                    {found,Who} ->
                        Who ! {sent,Key},
                        pop(S#data{a=change(Key,S#data.a)});
                    none -> S
                end.
            first(_,V) -> V.
            change(K,_) -> K.
            take(V) -> pop(#data{d=V}).
            pop(S) ->
                case first(S#data.d) of
                    {none,_} -> S;
                    {{found,{A,B,C}},Next} -> finish(A,B,C,S#data{d=Next})
                end.
            finish(A,B,C,S) -> {A,B,C,S}.
            peek(S) ->
                {_,Next} = first(S#data.d),
                case first(Next) of
                    {{found,{A,B}},_} -> effect(A,B);
                    {none,_} -> ok
                end,
                S#data{d=Next}.
            effect(A,B) -> put(A,B).
            inspect({{found,{A,A}},_}) -> A;
            inspect(_) -> other.
            first(V) -> hd(V).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "nested_rows.erl"));
        var pop = Body("pop");
        var peek = Body("peek");
        if (Value(Items(pop.First(i => Opcode(i) == Allocate), "Operands").First()) != 1
            || !pop.Any(i => Opcode(i) == Swap)
            || peek.Count(i => Opcode(i) == GetTupleElement) != 6
            || !Body("notify").Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 1)
            || !Body("inspect").Any(i => Opcode(i) == ExactEqualTest))
        {
            throw new InvalidOperationException(WrongNestedVariantRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedEffectRoots = "A guarded effect must share its continuation without retaining dead arguments.";

    private static void VerifyGuardedEffectRoots()
    {
        const string source = """
            -module(guarded_effects).
            -export([lookup/2,stop/1,observe/2]).
            lookup(P,X) -> dispatch(P,{get,X}).
            stop(P) -> dispatch(P,stop).
            dispatch(P,Cmd) ->
                if is_atom(P), Cmd /= stop -> mark(P); true -> ok end,
                if is_pid(P) -> finish(P,Cmd);
                   true -> case whereis(P) of
                               undefined -> {error,absent};
                               Found -> finish(Found,Cmd)
                           end
                end.
            mark(Name) -> put(marker,Name).
            finish(P,Cmd) -> {P,Cmd}.
            observe(P,Cmd) ->
                mark(before),
                if is_atom(P), Cmd /= stop -> mark(P); true -> ok end,
                {P,Cmd}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_effects.erl"));
        var dispatch = Body("dispatch");
        var compare = dispatch.Single(i => Opcode(i) == ExactNotEqualTest);
        if (dispatch.Any(i => Opcode(i) == Jump)
            || (string)Property(Items(compare, "Operands").ElementAt(1), "Kind") != "x"
            || !dispatch.Any(i => Opcode(i) == InitYRegisters)
            || !Body("observe").Any(i => Opcode(i) == ExactNotEqualTest
                && (string)Property(Items(i, "Operands").ElementAt(1), "Kind") == "y"))
        {
            throw new InvalidOperationException(WrongGuardedEffectRoots);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongReceiveColumnLifetimes = "Receive pattern tests must precede implicit guards and preserve live fields.";

    private static void VerifyReceiveColumnLifetimes()
    {
        const string source = """
            -module(inbox_columns).
            -export([run/1,open/2]).
            run(P) when is_pid(P) -> wait(P,0,none).
            wait(P,T,R) ->
                receive
                    {P,X} -> X;
                    {lost,R,worker,P,_Unused} -> {failed,reason}
                after T -> wait(P,infinity,erlang:monitor(process,P))
                end.
            open(P,R) ->
                receive
                    {P,X} -> X;
                    {lost,R,worker,P,Why} -> Why
                after 0 -> missing
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "inbox_columns.erl"));
        var wait = Body("wait");
        var open = Body("open");
        if (wait.Count(i => Opcode(i) == GetTupleElement) != 6
            || open.Count(i => Opcode(i) == GetTupleElement) != 7
            || wait.TakeWhile(i => Opcode(i) != ExactEqualTest).Count(i => Opcode(i) == GetTupleElement) != 4
            || open.TakeWhile(i => Opcode(i) != ExactEqualTest).Count(i => Opcode(i) == GetTupleElement) != 4
            || !wait.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").First()) == 2))
        {
            throw new InvalidOperationException(WrongReceiveColumnLifetimes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTaggedPairLifetime = "A consumed pair can supply the result register only after its last read.";

    private static void VerifyTaggedPairLifetime()
    {
        const string source = """
            -module(tagged_payload).
            -export([convert/3,keep/3]).
            convert(Dest,Input,Opts) ->
                case decode(Input, [key]) of
                    {k,P} -> submit(Dest,{submit,{key,P},Opts});
                    {error,_}=Error -> Error
                end.
            keep(Dest,Input,Opts) ->
                case decode(Input, [key]) of
                    {k,P}=Pair -> submit(Dest,{submit,{key,P},Opts,Pair});
                    {error,_}=Error -> Error
                end.
            decode(Input,_) -> erlang:hd(Input).
            submit(Dest,Payload) -> {Dest,Payload}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_payload.erl"));
        var convert = Body("convert");
        if (Opcode(convert[^1]) != CaseEnd || !convert.Any(i => Opcode(i) == GetTupleElement
                && Value(Items(i, "Operands").ElementAt(1)) == 1 && Value(Items(i, "Operands").Last()) == 0)
            || !Body("keep").Any(i => Opcode(i) == GetTupleElement
                && Value(Items(i, "Operands").ElementAt(1)) == 1 && Value(Items(i, "Operands").Last()) == 1))
        {
            throw new InvalidOperationException(WrongTaggedPairLifetime);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongListColumns = "List tests must keep the failure input and save only the live tail and context.";

    private static void VerifyListColumns()
    {
        const string source = """
            -module(list_columns).
            -export([read/1,make/1,contains/2,helper/1]).
            read([9|Rest]) -> helper(Rest).
            helper(X) -> {ok,X}.
            make([tag=T|Rest]) ->
                [T|lists:foldl(fun combine/2, Rest, [a,b])].
            combine(X,Acc) -> [X|Acc].
            contains([Needle|More],Text) ->
                case re:run(Text,Needle,[{capture,none}]) of
                    match -> true;
                    _ -> contains(More,Text)
                end;
            contains([],_) -> false.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "list_columns.erl"));
        var loop = Body("contains");
        if (Body("read").Any(i => Opcode(i) == Allocate || Opcode(i) == AllocateHeap)
            || !Body("make").Any(i => Opcode(i) == AllocateHeap && Value(Items(i, "Operands").First()) == 0)
            || !loop.Any(i => Opcode(i) == GetList && (string)Property(Items(i, "Operands").Last(), "Kind") == "y")
            || Array.FindIndex(loop, i => Opcode(i) == GetList) < Array.FindIndex(loop, i => Opcode(i) == Allocate))
        {
            throw new InvalidOperationException(WrongListColumns);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStagedRecordUpdates = "Record continuations must retain only the carrier after the last payload read.";

    private static void VerifyStagedRecordUpdates()
    {
        const string source = """
            -module(staged_record).
            -export([push/4,next/3]).
            -record(bucket,{jobs,backlog}).
            push(Job,Pid,Ref,S) ->
                case dict:size(S#bucket.jobs) of
                    0 -> go(Job,Pid,Ref,S);
                    _ -> S#bucket{backlog=queue:in({Job,Pid,Ref},S#bucket.backlog)}
                end.
            go(Job,Pid,Ref,S) -> Pid ! {Job,Ref}, S.
            next(Pid,X,S) ->
                case queue:is_empty(S#bucket.backlog) of
                    true -> start(Pid,X);
                    false -> ok
                end,
                S#bucket{backlog=queue:in({Pid,X},S#bucket.backlog)}.
            start(Pid,X) -> Pid ! X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "staged_record.erl"));
        foreach (string name in new[] { "push", "next" })
        {
            var body = Body(name);
            if (body.Count(i => Opcode(i) == IsTaggedTuple) != 1
                || body.Count(i => Opcode(i) == BadRecord) != 1
                || body.Count(i => Opcode(i) == UpdateRecord) != 1
                || !body.Any(i => Opcode(i) == TrimFrame && Value(Items(i, "Operands").Last()) == 1))
            {
                throw new InvalidOperationException(WrongStagedRecordUpdates);
            }
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRoutedFieldUpdates = "Tag selection must precede allocation and retain a badrecord exit for each source field.";

    private static void VerifyRoutedFieldUpdates()
    {
        const string source = """
            -module(routed_fields).
            -export([set/2,clear/2,other/2]).
            -record(config,{tags=[],groups=[],ids=[]}).
            set({tag,V},S) -> S#config{tags=lists:delete(V,S#config.tags)};
            set({group,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
            set({id,V},S) -> S#config{ids=lists:delete(V,S#config.ids)}.
            clear({g,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
            clear({t,V},S) -> S#config{tags=lists:delete(V,S#config.tags)}.
            other({g,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
            other(_,S) -> S.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "routed_fields.erl"));
        foreach (var (name, count) in new[] { ("set", 3), ("clear", 2) })
        {
            var body = Body(name);
            int select = Array.FindIndex(body, i => Opcode(i) == SelectValue);
            int allocation = Array.FindIndex(body, i => Opcode(i) == Allocate);
            if (select < 0 || allocation <= select
                || body.Count(i => Opcode(i) == IsTaggedTuple) != count
                || body.Count(i => Opcode(i) == BadRecord) != count
                || body.Count(i => Opcode(i) == UpdateRecord) != count)
            {
                throw new InvalidOperationException(WrongRoutedFieldUpdates);
            }
        }

        if (!Body("other").Any(i => Opcode(i) == Return))
        {
            throw new InvalidOperationException(WrongRoutedFieldUpdates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongConstructedRoots = "Tuple roots must follow definition order and survive only calls that need them.";

    private static void VerifyConstructedRoots()
    {
        const string source = """
            -module(constructed_values).
            -export([state/1,send/2,again/2,copy/1]).
            state(Name) ->
                finish({session,Name,off,dict:new(),queue:new(),sets:new(),maps:new()}).
            finish(State) -> State.
            send(Pid,S) ->
                case sets:to_list(S) of
                    [] -> ok;
                    V -> relay(Pid,{ready,self(),V})
                end.
            relay(Pid,Msg) -> Pid ! Msg.
            again(Pid,S) ->
                case sets:to_list(S) of
                    [] -> ok;
                    V -> erlang:put(previous,V), relay(Pid,{again,self(),V})
                end.
            copy(Name) ->
                finish({state,Name,queue:new(),dict:new(),Name,sets:new()}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "constructed_values.erl"));
        if (Value(Items(Body("send").Single(i => Opcode(i) == Allocate), "Operands").First()) != 1
            || Value(Items(Body("again").Single(i => Opcode(i) == Allocate), "Operands").First()) != 2)
        {
            throw new InvalidOperationException(WrongConstructedRoots);
        }

        const string retained = """
            -module(retained_inputs).
            -export([build/2]).
            build(Key, Value) ->
                _ = ensure(Key),
                finish({result,Key,Value}).
            ensure(Key) -> erlang:put(key,Key).
            finish(X) -> X.
            """;
        code = Code(CodeGeneration.CompileBeamModule(retained, "retained_inputs.erl"));
        var saves = Body("build").Where(i => Opcode(i) == Move).Take(2).ToArray();
        if (saves.Length != 2 || saves.Any(i =>
            Value(Items(i, "Operands").First()) + Value(Items(i, "Operands").Last()) != 1))
        {
            throw new InvalidOperationException(WrongConstructedRoots);
        }

        const string records = """
            -module(record_roots).
            -export([build/1,again/1]).
            -record(session,{name,active=false,sessions,queue,pending,modules,paths,patterns}).
            build(Name) ->
                finish(#session{name=Name,
                                sessions=dict:new(),
                                queue=queue:new(),
                                pending=queue:new(),
                                modules=sets:new(),
                                paths=sets:new(),
                                patterns=sets:new()}).
            again(Name) ->
                finish(#session{name=Name,sessions=dict:new(),queue=queue:new(),patterns=sets:new()}).
            finish(S) -> S.
            """;
        code = Code(CodeGeneration.CompileBeamModule(records, "record_roots.erl"));
        foreach (var name in new[] { "build", "again" })
        {
            var body = Body(name);
            int width = (int)Value(Items(body.Single(i => Opcode(i) == Allocate), "Operands").First());
            var slots = body.Where(i => Opcode(i) == Move).Select(i => (int)Value(Items(i, "Operands").Last()));
            if (!slots.SequenceEqual(Enumerable.Range(0, width).Reverse()))
            {
                throw new InvalidOperationException(WrongConstructedRoots);
            }
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallConstructors = "Nonthrowing calls must preserve root order and the next throwing call location.";

    private static void VerifyCallConstructors()
    {
        const string source = """
            -module(live_calls).
            -export([send/1,fold/2,short/0,safe/0,guarded/2,unsafe/1]).
            send(Value) ->
                deliver([node()|nodes()],key,Value),
                ok.
            deliver(List,Tag,Value) ->
                self() ! {Tag,List,Value}.
            fold(A,B) ->
                combine(A,B,[self()|nodes()],limit).
            combine(A,B,C,D) -> {A,B,C,D}.
            short() ->
                erlang:hd([node()|nodes()]).
            safe() ->
                consume({self(),registered()}).
            consume({Pid,Names}) -> {Pid,is_list(Names)}.
            guarded(X, Flag) ->
                case Flag of
                    true -> deliver([node()|nodes()],ready,X);
                    false -> X
                end.
            unsafe(X) ->
                lists:nth(X, [node()|nodes()]).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "live_calls.erl"));
        var send = Body("send");
        int trim = Array.FindIndex(send, i => Opcode(i) == TrimFrame);
        if (trim < 0 || Opcode(send[trim + 1]) != Line
            || Body("safe").Concat(Body("fold")).Any(i => Opcode(i) == Line)
            || Body("unsafe").Count(i => Opcode(i) == Line) != 1
            || !Body("unsafe").Zip(Body("unsafe").Skip(1))
                .Any(pair => Opcode(pair.First) == Line && Opcode(pair.Second) == TailExternalCallWithFrame)
            || Body("short").Any(i => Opcode(i) == PutList)
            || new[] { "send", "fold", "unsafe" }.Any(name =>
                Value(Items(Body(name).Single(i => Opcode(i) == BifZero), "Operands").Last()) != 0))
        {
            throw new InvalidOperationException(WrongCallConstructors);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBranchValues = "Terminal lookups must test before allocating and keep the incoming map live across guard failure.";

    private static void VerifyBranchValues()
    {
        const string source = """
            -module(branch_value).
            -export([lookup/0,select/2,choose/1,limit/1,other/1,write/2,retain/1,present/2]).
            lookup() ->
                case get(token) of
                    undefined ->
                        V = erlang:make_ref(),
                        put(token,V),
                        V;
                    V -> V
                end.
            select(A,B) ->
                case get(flag) of
                    yes -> A;
                    _ -> B
                end.
            choose(#{} = M) -> maps:get(key,M,[]);
            choose(V) when is_list(V) -> V;
            choose(_) -> [].
            limit(#{n := I}) when is_integer(I), 2 =< I -> I;
            limit(I) when is_integer(I), 2 =< I -> I;
            limit(_) -> none.
            other(#{} = M) -> maps:get(key,M,missing);
            other(_) -> other.
            write(A,B) ->
                case get(saved) of
                    A -> erlang:put(saved,B);
                    _ -> no
                end.
            retain(Key) ->
                case get(Key) of
                    undefined ->
                        V = erlang:make_ref(),
                        put(Key,V),
                        V;
                    V -> V
                end.
            present(Key,_Extra) ->
                case get(Key) of
                    undefined -> false;
                    _ -> true
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "branch_value.erl"));
        if (!Body("present").Any(i => Opcode(i) == BifOne && Value(Items(i, "Operands").Last()) == 0)
            || !TestsBeforeFrame("lookup") || !TestsBeforeFrame("retain")
            || Body("write").Concat(Body("select")).Any(i => Opcode(i) == Allocate)
            || Body("limit").Count(i => Opcode(i) == Move) != 2
            || Body("choose").Count(i => Opcode(i) == Move) != 1
            || Body("other").Count(i => Opcode(i) == Move) != 2)
        {
            throw new InvalidOperationException(WrongBranchValues);
        }

        bool TestsBeforeFrame(string function)
        {
            var body = Body(function);
            int test = Array.FindIndex(body, i => Opcode(i) == ExactEqualTest);
            int frame = Array.FindIndex(body, i => Opcode(i) == Allocate);

            return test >= 0 && frame > test;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongChunkScan = "Binary offset scans require a proven binary seed and a live cursor.";

    private static void VerifyChunkScan()
    {
        const string source = """
            -module(chunk_scan).
            -export([read/7,chunk/3,release/1,update/2]).
            read(F,G,SoFar,Handle,Name,Rest,S) ->
                case ?MODULE:chunk(Handle,Name,SoFar) of
                    {part,Bin} ->
                        split(list_to_binary([SoFar,Bin]),F,G,Handle,Name,Rest,S);
                    finished ->
                        ok=?MODULE:release(Handle),
                        Next=?MODULE:update([{Name,finished}|Rest],S),
                        F(binary_to_list(SoFar),Next);
                    Error -> exit(Error)
                end.
            split(B,F,G,H,N,R,S) when is_binary(B) ->
                search(byte_size(B)-1,B,F,G,H,N,R,S).
            search(0,B,F,G,H,N,R,S) ->
                read(F,G,B,H,N,R,S);
            search(Size,B,F,G,H,N,R,S) ->
                case B of
                    <<_Skipped:Size/binary, X/integer, Tail/binary>> when X==44; X==59; X==32 ->
                        {Part,_}=split_binary(B,Size+1),
                        Next=?MODULE:update([{Tail,N,H}|R],S),
                        F(binary_to_list(Part),Next);
                    _ -> search(Size-1,B,F,G,H,N,R,S)
                end.
            chunk(H,_,_) ->
                case get(H) of
                    [V|T] -> put(H,T),V;
                    _ -> finished
                end.
            release(fail) -> bad;
            release(_) -> ok.
            update(Items,S) -> {Items,S}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "chunk_scan.erl"));
        if (Body("read").Count(op => Opcode(op) == TrimFrame) != 2
            || Body("split").Any(op => Opcode(op) == IsBinary)
            || Body("search").Count(op => Opcode(op) == StartBinaryMatchKnown) != 1
            || Body("search").Count(op => Opcode(op) == SkipBinaryBits) != 1)
        {
            throw new InvalidOperationException(WrongChunkScan);
        }

        var exposed = source.Replace("[read/7", "[split/7,search/8,read/7", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(exposed, "chunk_scan.erl"));
        if (!Body("split").Any(op => Opcode(op) == IsBinary)
            || Body("search").Any(op => Opcode(op) == StartBinaryMatchKnown))
        {
            throw new InvalidOperationException(WrongChunkScan);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCallbackOptions = "Option tuples may reuse only dead registers and must preserve previous closures.";

    private static void VerifyCallbackOptions()
    {
        const string source = """
            -module(callback_options).
            -export([start/2,start/4,open/2,finish/2]).
            start(Path,Options) ->
                Acc=fun(X,A,S) -> {[X|A],S} end,
                case ?MODULE:open(Path,[flag]) of
                    {opened,Fd} ->
                        Empty=list_to_binary([]),
                        Items=[{Empty,Path,Fd}],
                        Opts=extend(Options,[{next,fun resume/3,Items},{collect,Acc},
                                             {lookup,fun find/2},{table,fun read_item/3,fun write_item/4,[]},
                                             {finish,fun close/1}]),
                        ?MODULE:finish([],Opts);
                    Error -> Error
                end.
            start(Path,C,State,Options) ->
                Pair={callbacks(C),State},
                Acc=fun(X,A,S) -> {[X|A],S} end,
                Hook=fun(X,S) -> {S,X} end,
                case ?MODULE:open(Path,[flag]) of
                    {opened,Fd} ->
                        Empty=list_to_binary([]),
                        Items=[{Empty,Path,Fd}],
                        Opts=extend(Options,[{collect,Acc},{finish,fun close/1},
                                             {next,fun resume/3,Items},{lookup,fun find/2},
                                             {hook,Hook},{table,fun read_item/3,fun write_item/4,[]},{pair,Pair}]),
                        ?MODULE:finish([],Opts);
                    Error -> Error
                end.
            callbacks(C) -> C.
            open(failed,_) -> failed;
            open(P,[flag]) -> {opened,{file,P}}.
            extend(A,B) -> A++B.
            finish([],Opts) -> Opts.
            resume(X,Y,Z) -> {X,Y,Z}.
            close(X) -> X.
            find(X,Y) -> {X,Y}.
            read_item(A,B,C) -> {A,B,C}.
            write_item(A,B,C,D) -> {A,B,C,D}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "callback_options.erl"));
        if (Body("start", 2).Count(op => Opcode(op) == MakeFun) != 6
            || Body("start", 4).Count(op => Opcode(op) == MakeFun) != 7
            || !Body("start", 2).Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 3)
            || !Body("start", 4).Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 5))
        {
            throw new InvalidOperationException(WrongCallbackOptions);
        }

        var capture = source.Replace("{S,X}", "{S,X,State}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(capture, "callback_options.erl"));
        if (Body("start", 4).Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").First()) == 5))
        {
            throw new InvalidOperationException(WrongCallbackOptions);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name && Convert.ToInt32(Property(item, "Arity")) == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongContinuationRows = "Record and list projections must retain the selector for case failures.";

    private static void VerifyContinuationRows()
    {
        const string source = """
            -module(continuation_rows).
            -export([read/3,write/4,find/3,resume/3,close/1,inspect/1,inspect_list/1,merge/2,end_item/1]).
            -record(box,{name,storage=none,extra}).
            read(_K,_N,#box{storage=none}) -> none;
            read(K,N,#box{storage=T}) ->
                case ets:lookup(T,{K,N}) of
                    [] -> none;
                    [{_Key,V}] -> V
                end.
            write(K,N,V,#box{storage=none}=S) ->
                T=ets:new(storage,[set,public]),
                write(K,N,V,S#box{storage=T});
            write(K,N,V,#box{storage=T}=S) ->
                ets:insert(T,{{K,N},V}),
                S.
            find([D|Ds],N,Default) ->
                X=filename:join(D,N),
                case ?MODULE:inspect(X) of
                    {yes,{entry,_,accept,_}} -> X;
                    _ -> find(Ds,N,Default)
                end;
            find([],_N,Default) -> Default.
            inspect(X) -> case X of "ok/file" -> {yes,{entry,x,accept,y}}; _ -> no end.
            resume(F,G,S) ->
                case ?MODULE:inspect_list(S) of
                    [{_X,done}|_] -> G(S);
                    [{A,B,C}|Rest] -> apply_state(F,G,A,C,B,Rest,S)
                end.
            apply_state(F,G,A,C,B,Rest,S) -> {F,G,A,C,B,Rest,S}.
            close(S) ->
                Items=?MODULE:inspect_list(S),
                case Items of
                    [{_X,done}|Rest] -> ?MODULE:merge(Rest,S);
                    [{_A,_B,C}|Rest] ->
                        closed=?MODULE:end_item(C),
                        ?MODULE:merge(Rest,S)
                end.
            inspect_list(X) -> X.
            merge(X,S) -> {next,X,S}.
            end_item(X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "continuation_rows.erl"));
        if (!Body("read").Any(op => Opcode(op) == CaseEnd)
            || Body("write").Count(op => Opcode(op) == AllocateHeap) != 1
            || Body("resume").Count(op => Opcode(op) == SelectTupleArity) != 1
            || Body("close").Count(op => Opcode(op) == SelectTupleArity) != 1
            || Value(Items(Body("find").First(op => Opcode(op) == GetList), "Operands").Last()) != 1)
        {
            throw new InvalidOperationException(WrongContinuationRows);
        }

        var repeated = source.Replace("{_A,_B,C}", "{A,A,C}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(repeated, "continuation_rows.erl"));
        if (Body("close").Count(op => Opcode(op) == ExactEqualTest) < 3)
        {
            throw new InvalidOperationException(WrongContinuationRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedStream = "Guarded scans and callback options must preserve failure values and live captures.";

    private static void VerifyGuardedStream()
    {
        const string source = """
            -module(guarded_stream).
            -export([parse/4,scan/1,acc/3,invoke/3,options/2,apply_hook/2]).
            -record(word,{pos,text}).
            parse(D,C,S,O) ->
                US={callbacks(C),S},
                A=fun(X,Acc,State) -> {[X|Acc], State} end,
                H=fun(Entity,State) ->
                      {Methods,Arg}=get_state(State),
                      case Entity of
                          {ignore,_,_} -> {[],State};
                          _ ->
                              case ?MODULE:invoke(Entity,Methods,Arg) of
                                  {failed,R} -> throw({failed,R});
                                  V -> {V,put_state({Methods,V},State)}
                              end
                      end
                  end,
                Options=options(O,[{acc,A},{hook,H},{state,US}]),
                ?MODULE:apply_hook(D,Options).
            callbacks(C) -> C.
            options(O,Items) -> O++Items.
            get_state(S) -> proplists:get_value(state,S).
            put_state(X,_) -> X.
            invoke(fail,_,_) -> {failed,expected};
            invoke(X,C,A) -> {X,C,A}.
            apply_hook(D,Options) ->
                F=proplists:get_value(hook,Options),F(D,Options).
            scan([C|Rest]) when C==32; C==13; C=:=9 -> scan(Rest);
            scan([]) -> skip;
            scan(_) -> keep.
            acc(X=#word{text=Text},Acc,S) ->
                case scan(Text) of
                    keep -> {[X#word{text=lists:flatten(Text)}|Acc],S};
                    skip -> {Acc,S}
                end;
            acc(X,Acc,S) -> {[X|Acc],S}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_stream.erl"));
        if (!Body("scan").Any(op => Opcode(op) == GetList && Value(Items(op, "Operands").Last()) == 0)
            || !Body("parse").Any(op => Opcode(op) == TrimFrame)
            || !Body("acc").Any(op => Opcode(op) == TrimFrame)
            || !Body("-parse/4-fun-1-").Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongGuardedStream);
        }

        var repeated = source.Replace("skip", "keep", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(repeated, "guarded_stream.erl"));
        if (Body("acc").Any(op => Opcode(op) == TrimFrame && Value(Items(op, "Operands").Last()) == 3))
        {
            throw new InvalidOperationException(WrongGuardedStream);
        }

        var readOriginal = source.Replace("scan(_) -> keep.", "scan(V) -> V.", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(readOriginal, "guarded_stream.erl"));
        if (Body("scan").Any(op => Opcode(op) == GetList && Value(Items(op, "Operands").Last()) == 0))
        {
            throw new InvalidOperationException(WrongGuardedStream);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongRequestFrame = "Correlated receives must scan early replies and retire slots after the last dependent call.";

    private static void VerifyTimedRequest()
    {
        const string source = """
            -module(timed_request).
            -export([wait_for/3,start/2,finish/2,each/2]).
            -record(box,{extra,n,active,names,tail}).
            wait_for(Token,Work,Limit) ->
                Timer=prepare(Token,Limit),
                Ref=erlang:monitor(process,timed_request),
                receive
                    {Token,yes} ->
                        release(Timer),
                        erlang:demonitor(Ref,[flush]),
                        {success,run(Work)};
                    {Token,expired=T} -> T;
                    {'DOWN',Ref,process,_Pid,_Reason}=Msg -> Msg
                end.
            prepare(X,Y) -> {X,Y}.
            release(T) -> put(timer,T).
            run(X) -> {ran,X}.
            each(N,List) -> walk(fun(X) -> put(seen,X) end,N-2,List).
            walk(_,0,_) -> done;
            walk(F,N,L) ->
                F(lists:last(L)),
                walk(F,N-1,lists:droplast(L)).
            start({P,K,X,Y},#box{}=Box) ->
                add(X>=Y,Y,{P,X},K,X,Y,Box).
            add(false,_,_,_,_,_,S) -> {denied,limit,S};
            add(true,T,From,Name,Req,Delay,#box{n=N,active=A,names=B}=S) ->
                R=make_ref(),
                W=worker(R,Req,prepare(Delay,T)),
                M=erlang:monitor(process,W),
                {ok,S#box{n=N+2,active=put_item(M,{Name,convert(From)},A),names=put_item(Name,combine(T,{W,R}),B)}}.
            worker(_,_,_) -> self().
            put_item(K,V,D) -> maps:put(K,V,D).
            combine(T,P) -> {T,P}.
            convert({keep,_}=X) -> X;
            convert({drop=D,From}) -> erlang:put(From,done),D.
            finish({closed,R,worker,Pid,Reason},#box{n=N,active=A,names=B}=S) ->
                {K,Who}=lookup(R,A),
                notify(Who,run(Reason)),
                S#box{n=N-2,active=maps:remove(R,A),names=done(lookup(K,B),Pid,Reason,K,B)};
            finish(Msg,S) ->
                erlang:put(warning,{bad,event,[Msg]}),
                S.
            notify(Who,Val) -> put(seen,{Who,Val}).
            done(_,_,_,K,B) -> maps:remove(K,B).
            lookup(K,D) -> maps:get(K,D).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "timed_request.erl"));
        if (Body("wait_for").Count(op => Opcode(op) == ReceiveMarkerClear) != 3
            || Body("wait_for").Any(op => Opcode(op) == ReceiveMarkerUse)
            || !Body("wait_for").Any(op => Opcode(op) == SelectTupleArity)
            || Body("add").Count(op => Opcode(op) == TrimFrame) != 3
            || Body("finish").Count(op => Opcode(op) == TrimFrame) != 1
            || Body("walk").Any(op => Opcode(op) is CallFun or CallFunTyped)
            || !Body("walk").Any(op => Opcode(op) == TrimFrame)
            || !Body("convert").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongRequestFrame);
        }

        var repeated = source.Replace("expired=T", "yes=T", StringComparison.Ordinal)
            .Replace("drop=D", "keep=D", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(repeated, "timed_request.erl"));
        if (Body("wait_for").Any(op => Opcode(op) == SelectValue) || Body("convert").Any(op => Opcode(op) == SelectValue))
        {
            throw new InvalidOperationException(WrongRequestFrame);
        }

        var open = source.Replace("each/2]", "each/2,convert/1,walk/3]", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(open, "timed_request.erl"));
        if (!Body("convert").Any(op => Opcode(op) == TestArity)
            || !Body("walk").Any(op => Opcode(op) is CallFun or CallFunTyped))
        {
            throw new InvalidOperationException(WrongRequestFrame);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProjectedDispatch = "Only distinct keys can share a dispatch table and a common report continuation.";

    private static void VerifyProjectedDispatch()
    {
        const string source = """
            -module(projected_dispatch).
            -export([handle/3,warn/2]).
            handle({job,T,K,V,Limit,Time},From,{state,_,_,D}=S) ->
                R=read(K,D),
                queue(size_of(R)=<Limit,R,{T,From},K,V,Time,S);
            handle(Req,From,S) ->
                {response,route(Req,From,S),S}.
            route({check,K},_,{state,_,_,D}) -> size_of(read(K,D));
            route(copy,_,S) -> S;
            route(length,_,{state,X,_,_}) -> lists:reverse(X);
            route({get,K},_,{state,_,_,D}) -> payload(read(K,D));
            route(index,_,{state,_,N,_}) -> N;
            route(keys,_,{state,_,_,D}) -> all(D);
            route(Req,From,_) ->
                ?MODULE:warn(unhandled,{event,request,[Req,From]}),
                rejected.
            queue(A,B,C,D,E,F,G) -> {A,B,C,D,E,F,G}.
            read(K,D) -> maps:get(K,D,[]).
            size_of(R) -> length(R).
            payload(R) -> {found,R}.
            all(D) -> maps:keys(D).
            warn(A,B) -> put(warning,{A,B}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projected_dispatch.erl"));
        if (Value(Items(Body("handle").First(op => Opcode(op) == Allocate), "Operands").First()) != 5
            || Body("route").Count(op => Opcode(op) == SelectValue) != 2
            || Body("route").Count(op => Opcode(op) == TestArity) != 1)
        {
            throw new InvalidOperationException(WrongProjectedDispatch);
        }

        var duplicate = source.Replace("{get,K},_,{state,_,_,D}", "{check,K},_,{other,_,_,D}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(duplicate, "projected_dispatch.erl"));
        if (Body("route").Count(op => Opcode(op) == SelectValue) == 2)
        {
            throw new InvalidOperationException(WrongProjectedDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCountedTransfer = "Checked projection and arithmetic must run before forwarding the remaining queue.";

    private static void VerifyCountedTransfer()
    {
        const string source = """
            -module(counted_transfer).
            -export([pop/5,perform/1]).
            pop({Count,Q},Key,_Reason,Name,Table) ->
                {{value,Item},Rest}=queue:out(Q),
                dispatch(Count-2,Key,Item,Rest,Name,Table).
            dispatch(N,K,{K,_},Q,Name,T) ->
                commit(N,Q,Name,T);
            dispatch(N,K,Item,Q,Name,T) ->
                write(Name,{N,remove(K,queue:from_list([Item]),Q)},T).
            commit(0,Q,Name,T) ->
                true=queue:is_empty(Q),
                drop(Name,T);
            commit(N,Q,Name,T) ->
                start(queue:head(Q)),
                write(Name,{N,Q},T).
            write(K,V,T) -> maps:put(K,V,T).
            drop(K,T) -> maps:remove(K,T).
            start(X) -> put(started,X).
            remove(K,Front,Q) -> queue:join(Front,queue:from_list([V || {Id,_}=V <- queue:to_list(Q),Id=/=K])).
            perform({M,F,A}) -> apply(M,F,A);
            perform([Fun|Args]) -> apply(Fun,Args);
            perform({Fun,A}) -> Fun(A);
            perform(Fun) -> Fun().
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "counted_transfer.erl"));
        if (Value(Items(Body("pop").First(op => Opcode(op) == Allocate), "Operands").First()) != 4
            || Body("dispatch").Count(op => Opcode(op) == TrimFrame) != 1
            || Body("perform").Count(op => Opcode(op) == CallFun) != 2
            || Body("perform").Count(op => Opcode(op) == SelectTupleArity) != 1
            || Body("commit").Count(op => Opcode(op) == BadMatch) != 1)
        {
            throw new InvalidOperationException(WrongCountedTransfer);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDeferredCalls = "Deferred pairs must retain exact receive matching and preserve the failure of a partial projection.";

    private static void VerifyDeferredCalls()
    {
        const string source = """
            -module(deferred_calls).
            -export([issue/2,revoke/2,dispatch/2,remove/2]).
            issue(_,off=No) -> No;
            issue(Ref,Ms) ->
                Message={Ref,wake},
                Token=erlang:send_after(Ms,self(),Message),
                {Token,Message}.
            revoke(Pair,Time) ->
                Result=issue(Pair,Time),
                cancel(Result).
            cancel(off=No) -> No;
            cancel({Timer,Message}) ->
                clear(Message,erlang:cancel_timer(Timer)).
            clear(Message,false) ->
                ok=receive Message -> ok after 20 -> missing end;
            clear(_,_) -> ok.
            dispatch({sync,P},R) -> gen_server:reply(P,R);
            dispatch(async,_) -> done.
            remove(Key,Queue) -> walk(Key,queue:new(),Queue).
            walk(Key,Front,Queue) ->
                {{value,Item},Back}=queue:out(Queue),
                step(Key,Item,Front,Back).
            step(Key,{Key,_},Front,Back) ->
                queue:join(Front,Back);
            step(Key,Item,Front,Back) ->
                walk(Key,queue:in(Item,Front),Back).
            """;
        const string selection = """
            -module(bound_selection).
            -export([take/2]).
            take(Needle,wait) ->
                ready=receive Needle -> ready after 15 -> empty end;
            take(_,_) -> bypass.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(selection, "bound_selection.erl"));
        if (Body("take").Count(op => Opcode(op) == ExactEqualTest) != 2
            || Body("take").Count(op => Opcode(op) == BadMatch) != 1)
        {
            throw new InvalidOperationException(WrongDeferredCalls);
        }

        code = Code(CodeGeneration.CompileBeamModule(source, "deferred_calls.erl"));
        if (Value(Items(Body("issue").First(op => Opcode(op) == AllocateHeap), "Operands").First()) != 1
            || Body("cancel").Any(op => Opcode(op) == TestArity)
            || Body("clear").Count(op => Opcode(op) == ExactEqualTest) != 2
            || Body("dispatch").Any(op => Opcode(op) == Allocate)
            || Body("step").TakeWhile(op => Opcode(op) != TestArity).Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongDeferredCalls);
        }

        var exposed = source.Replace("issue/2,", "issue/2,cancel/1,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(exposed, "deferred_calls.erl"));
        if (!Body("cancel").Any(op => Opcode(op) == TestArity))
        {
            throw new InvalidOperationException(WrongDeferredCalls);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongChoiceDomain = "Only closed calls can drop checks for the tag and arity of a producer result.";

    private static void VerifyChoiceDomain()
    {
        const string source = """
            -module(choice_domain).
            -export([lookup/2,count/2,first/2,limit/3,both/3]).
            lookup(K,D) ->
                {found,V}=search(K,D),
                V.
            count(K,D) -> project(search(K,D)).
            first(K,D) -> head(search(K,D)).
            limit(K,D,Default) -> choose(Default,search(K,D)).
            both(K,D,A) ->
                R=search(K,D),
                pass(A,R).
            pass(A,V) -> choose(A,V).
            search(K,D) ->
                case ets:lookup(D,K) of
                    [{K,V}] -> {found,V};
                    [] -> none
                end.
            project({found,{N,_}}) -> N;
            project(none) -> 42.
            head({found,{_,Q}}) ->
                {P,_}=queue:head(Q),
                {item,P};
            head(none) -> false.
            choose(_,none) -> missing;
            choose(D,_) -> D.
            """;
        const string actions = """
            -module(choice_actions).
            -export([push/3,drop/2,keys/1]).
            push(K,T,E) -> append(search(K,T),E).
            drop(K,T) -> trim(search(K,T)).
            keys(T) -> ets:foldl(fun({K,_},A) -> [K|A] end,[],T).
            search(K,T) ->
                case ets:lookup(T,K) of
                    [{K,V}] -> {ready,V};
                    [] -> missing
                end.
            append({ready,{N,Q}},Item) ->
                {N+2,queue:in(Item,Q)};
            append(missing,Item) ->
                mark(Item),
                {2,queue:from_list([Item])}.
            mark(X) -> put(mark,X).
            trim({ready,{N,Q}}) ->
                {_,Rest}=queue:split(1,Q),
                drain(fun({P,R})->P!{R,discard} end,N-1,Rest),
                N-1;
            trim(missing) -> 0.
            drain(F,_,Q) -> lists:foreach(F,queue:to_list(Q)).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(actions, "choice_actions.erl"));
        if (Body("append").Count(op => Opcode(op) == TrimFrame) != 1
            || Body("trim").Count(op => Opcode(op) == Swap) != 2
            || Body("keys").Any(op => Opcode(op) == AllocateHeap)
            || Value(Items(Body("-trim/1-fun-0-").First(op => Opcode(op) == AllocateHeap), "Operands").First()) != 0)
        {
            throw new InvalidOperationException(WrongChoiceDomain);
        }

        code = Code(CodeGeneration.CompileBeamModule(source, "choice_domain.erl"));
        if (Value(Items(Body("search").First(op => Opcode(op) == Allocate), "Operands").First()) != 1
            || Body("lookup").Any(op => Opcode(op) == TestArity)
            || Body("project").Any(op => Opcode(op) == IsTaggedTuple)
            || Body("head").Count(op => Opcode(op) == TestArity) != 2
            || Body("choose").Count(op => Opcode(op) == ExactEqualTest) != 1)
        {
            throw new InvalidOperationException(WrongChoiceDomain);
        }

        var open = source.Replace("lookup/2,", "lookup/2,project/1,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(open, "choice_domain.erl"));
        if (!Body("project").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongChoiceDomain);
        }

        var ambiguous = source.Replace("[] -> none", "[_] -> {other,0}; [] -> none", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(ambiguous, "choice_domain.erl"));
        if (!Body("project").Any(op => Opcode(op) == IsTaggedTuple)
            || !Body("lookup").Any(op => Opcode(op) is TestArity or IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongChoiceDomain);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongPacketChoices = "A binary choice must restore the cursor and prove every tuple exit before omitting a result tag.";

    private static void VerifyPacketChoices()
    {
        const string source = """
            -module(packet_choices).
            -export([read/2,choose/2,create/4]).
            read({packet,13,{1,2},Data},#{child:=#{cache:=H,count:=N,entry:={row,I,_,_}}=C}=S) ->
                case run(H,Data,N,I) of
                    {failure,_}=E -> E;
                    B ->
                        S1=S#{child=>C#{count=>N+2,cache=>H}},
                        {unpack(B),S1}
                end;
            read({packet,13,{1,2},Data},#{child:=#{count:=N,entry:={row,I,K,L},
                        policy:={pref,_,A,7},limits:=#{quota:=Q,trial:=T,allowed:=J}}=C}=S) ->
                H=case C of
                    #{cache:=Found} when Found =/= missing -> Found;
                    _ ->
                        Mode=?MODULE:choose(A,byte_size(K)),
                        ?MODULE:create(Mode,K,L,false)
                end,
                case run(H,Data,N,I) of
                    {failure,_} when T =:= true andalso J =:= false andalso Q > 1 ->
                        ignore(S,C,Q,A,Data,H);
                    {failure,_}=E -> E;
                    B when J =:= true andalso Q > 1 ->
                        accept(S,C,Q,N,B,H);
                    B ->
                        S1=S#{child=>C#{count=>N+2,cache=>H}},
                        {unpack(B),S1}
                end;
            read({packet,11,{1,2},<<4,9>>},S) -> {{packet,11,{1,3},<<4,9>>},S};
            read({packet,11,{1,2},<<_First,X>>},#{child:=#{policy:={pref,_,_,open}}}=S)
                when (X == 10 orelse X == 5) ->
                {{packet,11,{1,3},<<4,X>>},S};
            read({packet,10,{1,2},<<5>>},S) -> {{packet,10,{1,3},<<5>>},S};
            read({packet,T,{1,2},B},#{child:=#{policy:={pref,<<1>>,_,_}}}=S) ->
                {{packet,T,{1,3},B},S};
            read({packet,T,_,_},_) -> {failure,{unknown,T}}.
            run(H,Data,N,I) ->
                case ?MODULE:choose({H,N,I},Data) of
                    Bin when is_binary(Bin) -> Bin;
                    _ -> {failure,invalid}
                end.
            choose({_,_,_},D) -> D;
            choose(A,Size) -> {A,Size}.
            create(Mode,K,L,F) -> {Mode,K,L,F}.
            unpack(B) -> {data,B}.
            ignore(S,C,Q,A,D,H) -> {ignore,S,C,Q,A,D,H}.
            accept(S,C,Q,N,D,H) -> {accept,S,C,Q,N,D,H}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "packet_choices.erl"));
        var row = Body("read");
        if (row.Count(op => Opcode(op) == SelectValue) != 2
            || row.Count(op => Opcode(op) == TrimFrame) != 2
            || row.Count(op => Opcode(op) == SetBinaryPosition) != 1
            || row.Count(op => Opcode(op) == GetMapElements) != 10)
        {
            throw new InvalidOperationException(WrongPacketChoices);
        }

        var other = source.Replace("{failure,invalid}", "{other,invalid}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(other, "packet_choices.erl"));
        if (Body("read").Count(op => Opcode(op) == IsTaggedTuple) <= row.Count(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongPacketChoices);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongStateRows = "Nested map alternatives must share proven reads and preserve the failure edge of an open entry.";

    private static void VerifyStateRows()
    {
        const string source = """
            -module(state_rows).
            -export([go/3,choose/2,fresh/4]).
            go(T,D,S) -> Fixed=4, write(T,D,Fixed,S).
            write(T,D,4,#{state:=#{cached:=C,number:=N,entry:={row,I,_,L}}=M}=S) ->
                Args=[D,T],
                Out=apply_row(C,Args,N,I,L),
                {finish(done,{3,5},Out),S#{state:=M#{number:=N+2}}};
            write(T,D,4,#{state:=#{entry:={row,I,K,L},number:=N,options:={policy,_,A,8}}=M}=S) ->
                Args=[D,T],
                Mode=?MODULE:choose(A,byte_size(K)),
                C=?MODULE:fresh(Mode,K,L,true),
                Out=apply_row(C,Args,N,I,L),
                {finish(done,{3,5},Out),S#{state:=M#{number:=N+2,cached=>C}}};
            write(T,D,4,#{state:=#{number:=N,options:={policy,<<1>>,_,_}}=M}=S) ->
                {finish(T,{3,5},D),S#{state:=M#{number:=N+2}}}.
            apply_row(C,Args,N,I,L) -> {C,Args,N,I,L}.
            finish(T,V,D) -> {T,V,D}.
            choose(A,B) -> {A,B}.
            fresh(A,K,L,X) -> {A,K,L,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "state_rows.erl"));
        var row = Body("write");
        if (row.Count(op => Opcode(op) == GetMapElements) != 5
            || row.Count(op => Opcode(op) == TrimFrame) != 2
            || row.Count(op => Opcode(op) == PutMapExact) != 6
            || row.Count(op => Opcode(op) == ExactEqualTest) != 2)
        {
            throw new InvalidOperationException(WrongStateRows);
        }

        var exposed = source.Replace("go/3,", "go/3,write/4,", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(exposed, "state_rows.erl"));
        if (Body("write").Count(op => Opcode(op) == ExactEqualTest) < 3)
        {
            throw new InvalidOperationException(WrongStateRows);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongProtectedEffects = "Protected calls must release dead arguments and keep conditional effects inside the selected edge.";

    private static void VerifyProtectedEffects()
    {
        const string source = """
            -module(protected_effects).
            -export([act/4,invoke/4,send/4,compare/2]).
            -define(NOTE(R,S), fun() ->
                Level=case get(setting) of undefined -> first; L -> L end,
                case ?MODULE:compare(Level,check) of
                    skip -> ok;
                    _ -> ?MODULE:send(check,Level,#{label=>issue,fields=>[{reason,R},{trace,S}]},here)
                end
            end()).
            act(Mode,Data,A,B) ->
                try
                    N=iolist_size(Data),
                    Extra=prepare(N),
                    Arg=join(A,B),
                    case ?MODULE:invoke(Mode,Arg,Data,Extra) of
                        Bin when is_binary(Bin) -> Bin;
                        Reason ->
                            ?NOTE(Reason,process_info(self(),current_stacktrace)),
                            failed
                    end
                catch
                    _:Error:Trace ->
                        ?NOTE(Error,Trace),
                        caught
                end.
            prepare(N) -> {size,N}.
            join(A,B) -> {A,B}.
            invoke(normal,_,_,_) -> <<42>>;
            invoke(fail,_,_,_) -> error(failure);
            invoke(_,_,_,_) -> unexpected.
            compare(skip,_) -> skip;
            compare(_,_) -> log.
            send(_,Level,#{fields:=[{reason,R},{trace,_}]},_) -> put(result,{Level,R}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "protected_effects.erl"));
        var act = Body("act");
        if (act.Count(op => Opcode(op) == InitYRegisters) != 5
            || act.Count(op => Opcode(op) == TestHeap) != 2
            || act.Count(op => Opcode(op) == ExactNotEqualTest) != 2
            || act.Count(op => Opcode(op) == BuildStacktrace) != 1)
        {
            throw new InvalidOperationException(WrongProtectedEffects);
        }

        var guarded = source.Replace("Bin when is_binary(Bin)", "Bin when is_atom(Bin)", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(guarded, "protected_effects.erl"));
        if (Body("act").Any(op => Opcode(op) == IsBinary) || !Body("act").Any(op => Opcode(op) == IsAtom))
        {
            throw new InvalidOperationException(WrongProtectedEffects);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongVariantMaps = "Only a proven tagged variant can bypass the tuple test before a state update.";

    private static void VerifyVariantMaps()
    {
        const string source = """
            -module(variant_maps).
            -record(packet,{kind,payload,accepted=false}).
            -export([run/5]).
            run(#{state:=#{early:=_}=S}=Root,Limit,Seq,Data,Key) when is_binary(Data) ->
                process(Root,S,Limit,Seq,Data,Key).
            process(Root,#{early:=Early}=S,Limit,Seq,Data,Key) ->
                case P = decode(Data) of
                    #packet{kind=5,payload= <<42,_/binary>>} ->
                        R1=Root#{state=>S#{seq=>Seq+1}},
                        {P,R1};
                    #packet{kind=7,payload=B} ->
                        Rest = cost(Limit,B),
                        if Rest < 0 -> {error,{limit,Rest}};
                           true ->
                               E1=Early#{remaining=>Rest},
                               S1=S#{seq=>Seq+1,early=>E1,handle=>Key},
                               R2=Root#{state=>S1},
                               {P#packet{accepted=true},R2}
                        end;
                    #packet{kind=Kind} -> {error,{other,Kind}}
                end.
            cost(N,B) -> N-max(1,byte_size(B)).
            decode(B) ->
                Size=byte_size(B)-1,
                case B of
                    <<Raw:Size/binary,0:8>> -> decode(Raw);
                    <<Raw:Size/binary,Type:8>> when Type =:= 7 orelse Type =:= 5 orelse Type =:= 9 ->
                        case byte_size(Raw) > 3 of
                            true -> {failed,{overflow,byte_size(Raw)}};
                            false -> #packet{kind=Type,payload=Raw}
                        end;
                    _ -> {failed,empty}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "variant_maps.erl"));
        var process = Body("process");
        if (Value(Items(process.First(op => Opcode(op) == Allocate), "Operands").First()) != 7
            || process.Count(op => Opcode(op) == TestArity) != 1
            || process.Count(op => Opcode(op) == SelectValue) != 1
            || process.Count(op => Opcode(op) == CaseEnd) != 1
            || process.Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongVariantMaps);
        }

        var ambiguous = source.Replace("{failed,empty}", "{failed,empty,0,0}", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(ambiguous, "variant_maps.erl"));
        if (!Body("process").Any(op => Opcode(op) == IsTaggedTuple))
        {
            throw new InvalidOperationException(WrongVariantMaps);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNestedTransfers = "Map destructuring must retain the exact update and check unproven roots.";

    private static void VerifyNestedTransfers()
    {
        const string source = """
            -module(nested_transfers).
            -export([run/5, invalid/6]).
            run(#{state := #{pending := _} = S} = Root, A, B, C, H) ->
                update(Root,S,A,B,C,H).
            update(Root,#{pending := Pending} = S,A,B,C,H) ->
                Left = minus(A,B,C),
                New = Pending#{limit => Left},
                Updated = Root#{state => S#{pending := New, handle => H}},
                if Left < 0 -> {error, {threshold,{limit,Left}}};
                   true -> {ok, Updated}
                end.
            minus(A,B,C) -> A-B-C.
            invalid(Root,#{pending := Pending} = S,A,B,C,H) ->
                Left = minus(A,B,C),
                New = Pending#{limit => Left},
                Updated = Root#{state => S#{pending := New, handle => H}},
                if Left < 0 -> {error, {threshold,{limit,Left}}};
                   true -> {ok, Updated}
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "nested_transfers.erl"));
        var update = Body("update");
        if (Value(Items(update.First(op => Opcode(op) == Allocate), "Operands").First()) != 4
            || update.Count(op => Opcode(op) == IsMap) != 1
            || update.Count(op => Opcode(op) == PutMapExact) != 1
            || update.Count(op => Opcode(op) == PutMapAssoc) != 3
            || Body("invalid").Count(op => Opcode(op) == IsMap) < 2)
        {
            throw new InvalidOperationException(WrongNestedTransfers);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSharedSuffix = "Shared binary clauses must use one prefix match and retain their separate failure tests.";

    private static void VerifySharedSuffix()
    {
        const string source = """
            -module(shared_suffix).
            -export([run/1]).
            -record(packet,{kind,body}).
            run(Input) ->
                case classify(Input) of
                    {error,_}=Failure -> Failure;
                    Binary -> decode(Binary)
                end.
            classify(B) when is_binary(B) -> B;
            classify(_) -> {error,not_binary}.
            decode(B) ->
                Size=byte_size(B)-1,
                case B of
                    <<Raw:Size/binary,0:8>> -> decode(Raw);
                    <<Raw:Size/binary,Type:8>> when Type =:= 7 orelse Type =:= 5 orelse Type =:= 9 ->
                        case byte_size(Raw) > 3 of
                            true -> {failed,{overflow,byte_size(Raw)}};
                            false -> #packet{kind=Type,body=Raw}
                        end;
                    _ -> empty
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "shared_suffix.erl"));
        var decode = Body("decode");
        if (decode.Any(op => Opcode(op) is Allocate or AllocateHeap)
            || decode.Count(op => Opcode(op) == StartBinaryMatchKnown) != 1
            || decode.Count(op => Opcode(op) == GetBinarySegment) != 1
            || decode.Count(op => Opcode(op) == BinaryMatch) != 3
            || decode.Count(op => Opcode(op) == SelectValue) != 1
            || decode.Count(op => Opcode(op) == GcBifOne) != 2
            || !HasTypedSize(decode))
        {
            throw new InvalidOperationException(WrongSharedSuffix);
        }

        string partial = source.Replace("{error,_}=Failure", "{other,_}=Failure", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(partial, "shared_suffix.erl"));
        if (HasTypedSize(Body("decode")))
        {
            throw new InvalidOperationException(WrongSharedSuffix);
        }

        static bool HasTypedSize(object[] body)
        {
            var operand = Items(body.First(op => Opcode(op) == GcBifOne), "Operands").ElementAt(3);

            return operand.GetType().GetProperty("TypeIndex")!.GetValue(operand) is int;
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongSizedSuffix = "A checked dynamic suffix must keep the original match value and avoid a frame.";

    private static void VerifySizedSuffix()
    {
        const string source = """
            -module(sized_suffix).
            -export([mix/2,invalid/2]).
            mix(Word,Input) ->
                N = bit_size(Input) - 16,
                <<Prefix:N/bits,A:8,B:8>> = Input,
                Lo = Word band 255,
                Hi = (Word bsr 8) band 255,
                <<Prefix:N/bits,(A bxor Hi):8,(B bxor Lo):8>>.
            invalid(Word,Input) ->
                N = bit_size(Input) - 15,
                <<Prefix:N/bits,A:8,B:8>> = Input,
                Lo = Word band 255,
                Hi = (Word bsr 8) band 255,
                <<Prefix:N/bits,(A bxor Hi):8,(B bxor Lo):8>>.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "sized_suffix.erl"));
        var mix = Body("mix");
        var fail = mix.Single(op => Opcode(op) == BadMatch);
        if (mix.Any(op => Opcode(op) is Allocate or AllocateHeap)
            || mix.Count(op => Opcode(op) == StartBinaryMatchKnown) != 1
            || mix.Count(op => Opcode(op) == BinaryMatch) != 1
            || Value(Items(fail, "Operands").First()) != 1
            || Body("invalid").Any(op => Opcode(op) == StartBinaryMatchKnown))
        {
            throw new InvalidOperationException(WrongSizedSuffix);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMeasuredPairs = "Pair fields consumed by a tail call must remain in X. Only closed header tuples may be folded.";

    private static void VerifyMeasuredPairs()
    {
        const string source = """
            -module(measured_pairs).
            -export([wrap/2,fold/4,mixed/4,unsafe/2,unproven/3]).
            wrap(Type,Data) -> header(Type,{1,9},Data).
            header(Type,{A,B},Data) ->
                Len = iolist_size(Data),
                [<<Type,A,B,Len:16>>,Data].
            fold(T,[H|R],S,A) ->
                {Out,Next} = step(T,H,S),
                fold(T,R,Next,[Out|A]);
            fold(_Unused,[],S,A) ->
                {lists:reverse(A),S}.
            step(T,H,S) -> {{T,H},S+1}.
            mixed(T,[H|R],S,A) ->
                {Out,Next} = maybe_step(T,H,S),
                mixed(T,R,Next,[Out|A]);
            mixed(_,[],S,A) ->
                {lists:reverse(A),S}.
            maybe_step(ok,H,S) -> {H,S};
            maybe_step(_,_,_) -> invalid.
            unsafe(T,D) -> unproven(T,{1,9},D).
            unproven(T,{A,B},D) ->
                Len = iolist_size(D),
                [<<T,A,B,Len:16>>,D].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "measured_pairs.erl"));
        var header = Body("header");
        var loop = Body("fold");
        var frame = loop.First(op => Opcode(op) == Allocate);
        var binary = header.Single(op => Opcode(op) == CreateBinary);
        if (Value(Items(frame, "Operands").First()) != 3
            || Value(Items(binary, "Operands").ElementAt(1)) != 4
            || header.Any(op => Opcode(op) == IsTuple)
            || !Body("unproven").Any(op => Opcode(op) == IsTuple)
            || !Body("mixed").Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongMeasuredPairs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongDefaultTransfer = "Map failures must precede allocation. Only live fields may cross calls.";

    private static void VerifyDefaultTransfer()
    {
        const string source = """
            -module(default_transfer).
            -export([pass/2,split/2,combine/2,convert/1,pack/2]).
            -record(fields, {x,y}).
            pass(D,M) ->
                Max = maps:get(bound,M,4),
                X = ?MODULE:combine(D,Max),
                finish(simple,X,M).
            split(D,M) ->
                Max = maps:get(bound,M,4),
                case iolist_size(D) of
                    N when N > Max ->
                        X = ?MODULE:combine(?MODULE:convert(D), Max),
                        finish(big,X,M);
                    _ -> finish(small,D,M)
                end.
            pack(#fields{x=A,y=B},M) -> finish(packed, <<A,B:16>>,M).
            combine(D,N) -> {D,N}.
            convert(D) -> iolist_to_binary(D).
            finish(Tag,Data,M) -> {Tag,Data,M}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "default_transfer.erl"));
        var direct = Body("pass");
        var split = Body("split");
        var pack = Body("pack");
        if (Array.FindIndex(direct, op => Opcode(op) == IsMap) is not (>= 0 and var check)
            || Array.FindIndex(direct, op => Opcode(op) == Allocate) <= check
            || split.Count(op => Opcode(op) == TrimFrame) != 2
            || split.Count(op => Opcode(op) == GetMapElements) != 1
            || pack.Any(op => Opcode(op) is Allocate or AllocateHeap)
            || !pack.Any(op => Opcode(op) == CreateBinary))
        {
            throw new InvalidOperationException(WrongDefaultTransfer);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongClampedSizes = "Clamped sizes must preserve the live source, bound and projection proof.";

    private static void VerifyClampedSizes()
    {
        const string source = """
            -module(clamped_sizes).
            -export([cost/2,adjust/3,run/2,mixed/2]).
            -record(part, {value}).
            cost(N, B) -> N - max(3, byte_size(B)).
            adjust(N, K, B) ->
                Fixed = 2,
                N - max(3, byte_size(B) -
                         Fixed - extra(K)).
            extra(first) -> 5;
            extra(_) -> 11.
            run(N,B) ->
                case X = split(B) of
                    {part, D} -> paid(N,D);
                    _ -> X
                end.
            paid(N,B) -> N - max(2,byte_size(B)).
            split(<<0,B/binary>>) -> split(B);
            split(<<2,B/binary>>) -> #part{value = B};
            split(<<1,B/binary>>) ->
                case byte_size(B) > 5 of
                    true -> {reject, B};
                    false -> {part, B}
                end;
            split(_) -> {reject, other}.
            mixed(N,B) ->
                case choose(B) of
                    {part, D} -> other(N,D)
                end.
            choose(<<1,B/binary>>) -> {part, B};
            choose(_) -> {part, other}.
            other(N,B) -> N - max(2,byte_size(B)).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "clamped_sizes.erl"));
        var adjust = Body("adjust");
        var subtract = adjust.Where(op => Opcode(op) == GcBifTwo).ToArray();
        var projected = Items(Body("paid").Single(op => Opcode(op) == GcBifOne), "Operands").ElementAt(3);
        var mixed = Items(Body("other").Single(op => Opcode(op) == GcBifOne), "Operands").ElementAt(3);
        if (Body("cost").Any(op => Opcode(op) is Allocate or AllocateHeap)
            || subtract.Length != 3
            || Value(Items(subtract[0], "Operands").ElementAt(1)) != 3
            || Property(projected, "TypeIndex") is not int index
            || (byte)Property(Items(Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure")), "Entries").ElementAt(index), "SizeUnit") != BitSyntaxDefaults.BinaryUnit
            || mixed.GetType().GetProperty("TypeIndex")!.GetValue(mixed) is int)
        {
            throw new InvalidOperationException(WrongClampedSizes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardSizes = "Size guards must keep both source registers and route failures before the call frame.";

    private static void VerifyGuardSizes()
    {
        const string source = """
            -module(guarded_sizes).
            -export([equal/2,check/1,guarded/2,decode/2]).
            -record(item,{status,payload}).
            equal(A,B) when byte_size(A) =:= byte_size(B) -> guarded_sizes:guarded(A,B);
            equal(_,_) -> different.
            guarded(A,B) -> {called,A,B}.
            check(B) when byte_size(B) =< 3 ->
                R=guarded_sizes:decode(key,B),
                case R#item.status of
                    valid -> consume(R#item.payload);
                    Reason -> {failure,Reason}
                end;
            check(B) when is_binary(B) -> {failure,{oversize,byte_size(B)}}.
            decode(key,<<1>>) -> #item{status=valid,payload=42};
            decode(key,<<0>>) -> bad;
            decode(key,_) -> #item{status=no}.
            consume(X) -> {accepted,X}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_sizes.erl"));
        var equal = Body("equal");
        var check = Body("check");
        int frame = Array.FindIndex(check, op => Opcode(op) == Allocate);
        if (equal.Any(op => Opcode(op) is Allocate or AllocateHeap)
            || equal.Count(op => Opcode(op) == GcBifOne) != 2
            || frame <= 0 || !check.Take(frame).Any(op => Opcode(op) == GcBifOne)
            || Value(Items(check[frame], "Operands").First()) != 0
            || !check.Any(op => Opcode(op) == BadRecord))
        {
            throw new InvalidOperationException(WrongGuardSizes);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMeasuredProducts = "Split the measured alternatives and retain the original callback value across all diagnostics.";

    private static void VerifyMeasuredProducts()
    {
        const string source = """
            -module(guarded_products).
            -export([run/2,handle/4,track/4,act/2]).
            -record(cfg,{limit,handler,ref,id}).
            -record(entry,{id,part}).
            run(#cfg{}=C,R) -> choose(C,R).
            choose(#cfg{limit=Max}=C,R) ->
                #entry{part=Field}=R,
                case Field of
                    {parts,L} when is_list(L) andalso length(L) >= 1 ->
                        case measure(C,L) of
                            {N,A} when N =< (Max-5) ->
                                guarded_products:track(3,group,small,[mark,C|[N,Max]]),
                                V={parts,A},
                                P=R#entry{part=V},
                                Q=convert(C,P),
                                Out={result,Q},
                                finish(C,Out);
                            {N,A} ->
                                guarded_products:track(3,group,big,[mark,C|[N,Max]]),
                                split(C,R,A)
                        end;
                    _ ->
                        Q=convert(C,R),
                        Out={result,Q},
                        finish(C,Out)
                end.
            measure(_,L) -> {length(L),lists:reverse(L)}.
            split(_,_,A) -> {big,A}.
            convert(_,X) -> X.
            finish(_,Out) -> Out.
            track(_,_,Label,Values) -> put(log,{Label,Values}).
            handle(C,F,X,Extra) ->
                #cfg{handler=M,ref=H}=C,
                guarded_products:track(3,group,beginning,[mark,C|[{data,X},{method,F}]]),
                Args=[H,X|Extra],
                case catch apply(M,F,Args) of
                    good -> {done,X};
                    {skip,Why} ->
                        guarded_products:track(3,group,skipped,[mark,C|[{data,X},{skip,Why}]]),
                        {bad,{skipped,Why}};
                    {wrong,Why} ->
                        mark(C#cfg.id),
                        guarded_products:track(3,group,fault,[mark,C|[{data,X},{wrong,Why}]]),
                        describe(one,[F,H,Why]),
                        {bad,{failed,Why}};
                    {'EXIT',Why}=All ->
                        mark(C#cfg.id),
                        guarded_products:track(3,group,fault,[mark,C|[{data,X},{exit,Why}]]),
                        describe(two,[F,H,Why]),
                        {bad,{failed,All}};
                    Other ->
                        mark(C#cfg.id),
                        guarded_products:track(3,group,fault,[mark,C|[{data,X},{other,Other}]]),
                        describe(three,[F,H,Other]),
                        {bad,{failed,Other}}
                end.
            act(_,Value) -> Value.
            mark(Id) -> put(id,Id).
            describe(Key,Values) -> put(info,{Key,Values}).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_products.erl"));
        var choose = Body("choose");
        var handle = Body("handle");
        int close = Array.FindIndex(handle, op => Opcode(op) == CatchEnd);
        if (choose.Count(op => Opcode(op) == Allocate) != 2
            || choose.Any(op => Opcode(op) is BadRecord or CaseEnd)
            || !choose.Any(op => Opcode(op) == BadMatch && Value(Items(op, "Operands").First()) == 1)
            || close < 0 || Opcode(handle[close + 6]) != SelectValue
            || handle.Count(op => Opcode(op) == TrimFrame) != 7
            || !handle.Any(op => Opcode(op) == BadMatch))
        {
            throw new InvalidOperationException(WrongMeasuredProducts);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtFold = "A checked list fold must save the whole caught result and keep the payload for the binary-size guard.";

    private const string WrongFoldTarget = "The list proof must agree during planning and emission so later tail calls retain the correct entry.";

    private static void VerifyCaughtFold()
    {
        const string source = """
            -module(binary_fold).
            -export([run/2,apply_one/3]).
            -record(info,{id,mod,args,version}).
            run(#info{}=C,L) when length(L) >= 0 -> catch collect(C,L,0,[]).
            collect(_,[],N,S) -> {N,lists:reverse(S)};
            collect(#info{mod=M,args=A,version=V}=C,[X|T],N,S) ->
                case catch M:apply_one(A,V,X) of
                    {ready,B} when is_binary(B) -> collect(C,T,N+byte_size(B),[B|S]);
                    {'EXIT',{undef,_}} -> throw({failure,missing});
                    {failure,missing}=D -> throw(D);
                    {failure,R} -> note(C#info.id),throw({failure,{M,apply_one,[A,X],R}});
                    Other -> note(C#info.id),throw({failure,{M,apply_one,[A,X],Other}})
                end.
            apply_one(_,_,X) -> X.
            note(X) -> keep({X,event}).
            keep({X,Key}) -> put(Key,X).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "binary_fold.erl"));
        var target = Items(code, "Functions").Single(item => (string)Property(item, "Name") == "keep");
        int entry = (int)Property(target, "EntryLabel");
        if (!Body("note").Any(op => Opcode(op) == TailLocalCall
            && Value(Items(op, "Operands").ElementAt(1)) == entry))
        {
            throw new InvalidOperationException(WrongFoldTarget);
        }

        var ops = Body("collect");
        int end = Array.FindIndex(ops, op => Opcode(op) == CatchEnd);
        var table = Call(Type("BeamTypeTableReader"), "Read", Property(code, "Structure"));
        var types = Items(table, "Entries").ToArray();
        var operand = Items(ops.Single(op => Opcode(op) == GcBifOne), "Operands").ElementAt(3);
        if (Property(operand, "TypeIndex") is not int typeIndex
            || (byte)Property(types[typeIndex], "SizeUnit") != BitSyntaxDefaults.BinaryUnit)
        {
            throw new InvalidOperationException(WrongCaughtFold);
        }

        if (end < 0 || Opcode(ops[end + 1]) != Move || Opcode(ops[end + 6]) != SelectValue
            || !ops.Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == 9)
            || ops.Any(op => Opcode(op) is BadRecord or IsNonemptyList)
            || ops.Count(op => Opcode(op) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongCaughtFold);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongGuardedDispatch = "Test guarded record fields before committing to a branch frame. Keep the open tuple fallback.";

    private static void VerifyGuardedDispatch()
    {
        const string source = """
            -module(guarded_dispatch).
            -export([run/2,observe/4]).
            -record(conf,{version,limit,mode}).
            -record(entry,{data}).
            run(#conf{mode=S,limit=L,version=V}=C,B)
                when S == all; is_integer(S), S > 1, is_integer(V), V >= 4, is_integer(L), L >= 12 ->
                catch process_entry(C,B);
            run(C,B) when is_record(B,entry) ->
                guarded_dispatch:observe(4,tag,first,[marker,C|[B]]),
                X={saved,convert(C,B)},
                finish(C,X);
            run(C,B) when is_tuple(B),element(1,B) == plain ->
                guarded_dispatch:observe(4,tag,second,[marker,C|[B]]),
                X={saved,B},
                finish(C,X).
            process_entry(_,B) -> throw({caught,B}).
            observe(_,_,T,_) -> put(event,T).
            convert(_,B) -> {converted,B}.
            finish(_,X) -> X.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "guarded_dispatch.erl"));
        var ops = Body("run");
        int frame = Array.FindIndex(ops, op => Opcode(op) == Allocate);
        if (frame < 0 || Value(Items(ops[frame], "Operands").First()) != 1
            || ops.Take(frame).Count(op => Opcode(op) == IsInteger) != 3
            || ops.Count(op => Opcode(op) == AllocateHeap) != 2
            || !ops.Any(op => Opcode(op) == BifTwo) || !ops.Any(op => Opcode(op) == TrimFrame))
        {
            throw new InvalidOperationException(WrongGuardedDispatch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongForwardedRecord = "A checked record may flow through a recursive local call. Exported inputs still require validation.";

    private static void VerifyForwardedRecord()
    {
        const string source = """
            -module(projected_record).
            -export([run/3,other/5]).
            -record(item,{id,body,number,marker}).
            run(A,B,L) ->
                #item{id=_}=B,
                walk(A,B,L,2,[]).
            walk(A,B,[H],I,S) ->
                R=map_one(A,B,H,I,last),
                {done,lists:reverse([{I,R}|S])};
            walk(A,B,[H|T],I,S) ->
                R=map_one(A,B,H,I,more),
                walk(A,B,T,I+1,[{I,R}|S]).
            map_one(A,B,H,I,Flag) ->
                Res={part,[H]},
                T=B#item{body=Res,number=I,marker=Flag},
                X=convert(A,T),
                Y={wrapped,X},
                case respond(A,Y) of
                    {ready,Value} -> Value;
                    Error -> throw(Error)
                end.
            other(A,B,H,I,Flag) ->
                Res={part,[H]},
                T=B#item{body=Res,number=I,marker=Flag},
                X=convert(A,T),
                Y={wrapped,X},
                case respond(A,Y) of
                    {ready,Value} -> Value;
                    Error -> throw(Error)
                end.
            convert(_,X) -> X.
            respond(fail,_) -> {failed,reason};
            respond(_,Y) -> {ready,Y}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projected_record.erl"));
        var map = Body("map_one");
        int update = Array.FindIndex(map, op => Opcode(op) == UpdateRecord);
        if (update < 0 || map.Any(op => Opcode(op) == BadRecord)
            || !map.Any(op => Opcode(op) == AllocateHeap && Value(Items(op, "Operands").First()) == 1)
            || !Body("other").Any(op => Opcode(op) == BadRecord))
        {
            throw new InvalidOperationException(WrongForwardedRecord);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongNumberedFrames = "Split the singleton and recursive frame after extracting the head and tail. Keep the index increment after the call.";

    private static void VerifyNumberedListFrames()
    {
        const string source = """
            -module(numbered_map).
            -export([run/3,open/3]).
            run(A,B,L) when is_list(L) -> walk(A,B,L,2,[]).
            walk(A,B,[H],I,S) ->
                R=combine(A,B,H,I,last),
                {ready,lists:reverse([{I,R}|S])};
            walk(A,B,[H|T],I,S) ->
                R=combine(A,B,H,I,more),
                walk(A,B,T,I+2,[{I,R}|S]).
            open(A,B,L) -> step(A,B,L,0,[]).
            step(A,B,[H],I,S) ->
                R=combine(A,B,H,I,last),
                {ready,lists:reverse([{I,R}|S])};
            step(A,B,[H|T],I,S) ->
                R=combine(A,B,H,I,more),
                step(A,B,T,I+2,[{I,R}|S]).
            combine(A,B,H,I,F) -> {A,B,H,I,F}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "numbered_map.erl"));
        var walk = Body("walk");
        var widths = walk.Where(op => Opcode(op) == Allocate).Select(op => (int)Value(Items(op, "Operands").First())).ToArray();
        int split = Array.FindIndex(walk, op => Opcode(op) == IsNil);
        int increment = Array.FindIndex(walk, op => Opcode(op) == GcBifTwo);
        if (widths is not [2, 5] || split <= 0 || Opcode(walk[split - 1]) != GetList
            || split >= Array.FindIndex(walk, op => Opcode(op) == Allocate)
            || increment <= Array.FindLastIndex(walk, op => Opcode(op) == LocalCall)
            || !walk.Any(op => Opcode(op) == TrimFrame)
            || !Body("step").Any(op => Opcode(op) == IsNonemptyList))
        {
            throw new InvalidOperationException(WrongNumberedFrames);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongCaughtPair = "A caught result and its payload need distinct live slots through guarded dispatch.";

    private static void VerifyCaughtPairSlots()
    {
        const string source = """
            -module(caught_reply).
            -export([run/2,guarded/3,other/3,invoke/3,notify/4]).
            -record(ctx,{id,mod,opts,ver}).
            run(#ctx{mod=M,opts=O,ver=V}=C,X) ->
                case catch M:invoke(O,V,X) of
                    {done,R} -> {done,R};
                    {'EXIT',{undef,_}} -> {failure,missing};
                    {failure,missing}=Special -> Special;
                    {failure,E} -> note(C#ctx.id), {failure,{M,invoke,[O,V,X],E}};
                    Else -> note(C#ctx.id), {failure,{M,invoke,[O,V,X],Else}}
                end.
            guarded(#ctx{ver=V}=C,T,X) ->
                caught_reply:notify(10,check,T,[marker,C,X]),
                M=C#ctx.mod,
                O=C#ctx.opts,
                case catch M:invoke(O,V,X) of
                    {done,R} when is_binary(R) -> {done,R};
                    {'EXIT',{undef,_}} -> note(C#ctx.id), Why=missing, {failure,{M,invoke,[O,X],Why}};
                    {failure,E} -> note(C#ctx.id), {failure,{M,invoke,[O,X],E}};
                    Else -> note(C#ctx.id), {failure,{M,invoke,[O,X],Else}}
                end.
            other(#ctx{ver=V}=C,T,X) ->
                Y=prepare(C,V,X),
                caught_reply:notify(10,check,T,[marker,C,Y]),
                M=C#ctx.mod,
                O=C#ctx.opts,
                case catch M:invoke(O,V,Y) of
                    {done,R} when is_atom(R) -> {done,R};
                    {failure,E} -> note(C#ctx.id), {failure,{M,[O,Y],E}};
                    Else -> note(C#ctx.id), {failure,{M,[O,Y],Else}}
                end.
            prepare(_,_,X) -> X.
            invoke(_,_,X) -> X.
            notify(_,_,_,_) -> ok.
            note(Id) -> put(event,Id).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "caught_reply.erl"));
        foreach (var name in new[] { "run", "guarded" })
        {
            var ops = Body(name);
            int close = Array.FindIndex(ops, op => Opcode(op) == CatchEnd);
            int select = Array.FindIndex(ops, op => Opcode(op) == SelectValue);
            if (close < 0 || select != close + 6 || Opcode(ops[close + 1]) != Move
                || Value(Items(ops[close + 1], "Operands").Last()) != Value(Items(ops[close], "Operands").First())
                || Opcode(ops[select - 1]) != GetTupleElement || Value(Items(ops[select - 1], "Operands").Last()) != 0
                || !ops.Any(op => Opcode(op) == TrimFrame)
                || name == "guarded" && !ops.Any(op => Opcode(op) == IsBinary))
            {
                throw new InvalidOperationException(WrongCaughtPair);
            }
        }

        if (!Body("other").Any(op => Opcode(op) == IsAtom))
        {
            throw new InvalidOperationException(WrongCaughtPair);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongTagTransfer = "Check the complete local return set before removing a pair failure and schedule literal columns in term order.";

    private static void VerifyTaggedTransfers()
    {
        const string source = """
            -module(tagged_transfer_probe).
            -export([run/3,decide/3,relay/3,dispatch/4,open/3,external/3,choose/3]).
            -record(cfg,{id,mode}).
            run(C,T,B) ->
                case decide(C,T,B) of
                    {ready,X} -> relay(C,false,X);
                    {failed,R} -> {failed,R}
                end.
            decide(_,true,B) -> {ready,B};
            decide(_,_,B) -> {failed,B}.
            relay(#cfg{mode=extra}=C,Flag,B) -> dispatch(C,send,B,[Flag]);
            relay(#cfg{mode=true}=C,true,B) -> dispatch(C,retry,B,[]);
            relay(C,_,B) -> dispatch(C,send,B,[]).
            dispatch(C,T,B,L) -> {C,T,B,L}.
            open(C,T,B) ->
                case choose(C,T,B) of
                    {ready,X} -> relay(C,false,X);
                    {failed,R} -> {failed,R}
                end.
            choose(_,true,B) -> {ready,B};
            choose(_,false,B) -> {failed,B};
            choose(_,_,B) -> {other,B}.
            external(C,T,B) -> open(C,T,B).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "tagged_transfer_probe.erl"));
        var closed = Body("run");
        var open = Body("open");
        var relay = Body("relay");
        int select = Array.FindIndex(relay, op => Opcode(op) == SelectValue);
        if (closed.Any(op => Opcode(op) is IsTaggedTuple or CaseEnd)
            || !closed.Any(op => Opcode(op) == ExactEqualTest)
            || !open.Any(op => Opcode(op) == CaseEnd)
            || select < 0 || Opcode(relay[select + 2]) != ExactEqualTest)
        {
            throw new InvalidOperationException(WrongTagTransfer);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private static void VerifyCombinedFailureOrder()
    {
        const string source = """
            -module(failure_order_probe).
            -export([ahead/1, zoom/1]).
            -callback inspect(term()) -> term().
            ahead(K) -> fun(X) when is_atom(X) -> {K,X} end.
            zoom(K) -> fun(X) when is_integer(X) -> {K,X} end.
            """;
        byte[] image = CodeGeneration.CompileBeamModule(source, "failure_order_probe.erl");
        var chunks = BeamDocumentationEmissionChecks.Chunks(image);
        string names = System.Text.Encoding.UTF8.GetString(chunks.Single(chunk => chunk.Id == "AtU8").Data);
        int first = names.IndexOf("-ahead/1-inlined-0-", StringComparison.Ordinal);
        int middle = names.IndexOf("-inlined-behaviour_info/1-", StringComparison.Ordinal);
        int last = names.IndexOf("-zoom/1-inlined-0-", StringComparison.Ordinal);
        if (first < 0 || middle <= first || last <= middle)
        {
            throw new InvalidOperationException(WrongCombinedFailureOrder);
        }
    }

    private static void VerifyDelayedRecordArguments()
    {
        const string source = """
            -module(projection_probe).
            -export([route/2, package/2, pipeline/4, render/4, finish/2]).
            -record(wide,{task,app,batch}).
            -record(narrow,{key,ignored}).
            -record(settings,{dest,env,opts}).
            -record(doc,{kind,attrs=[],marker}).
            -record(pair,{name,text}).

            route(#wide{}=R,C) -> pipeline(R#wide.task,R#wide.app,R#wide.batch,C);
            route(#narrow{}=R,C) -> package(R#narrow.key,C).
            package(K,C) ->
                O=C#settings.opts,
                D=C#settings.dest,
                E=C#settings.env,
                packaged(K,D,E,O).
            packaged(K,D,E,O) -> {K,D,E,O}.

            pipeline(P,A,M,C) ->
                D=C#settings.dest,
                E=C#settings.env,
                O=C#settings.opts,
                T=header(A,O),
                Theme=theme(O),
                {Data,Flag}=produce(P,D,M,E,O),
                audit(D,Data,T,Theme,O),
                render(D,T,E,O),
                confirm(D,T),
                post(A,Data,D),
                prefinal(D,O),
                final_step(D),
                case Flag of true -> exit(blocked); false -> complete end.
            header(A,O) -> {A,O}.
            theme(O) -> {theme,O}.
            produce(P,D,M,E,O) -> {{D,M,E,O},P}.
            audit(D,{D,_,_,O},{_,O},{theme,O},O) -> approved.
            confirm(_,_) -> confirmed.
            post(A,{D,A,_,_},D) -> posted.
            prefinal(_,_) -> accepted.
            final_step(stop) -> throw(late);
            final_step(_) -> ready.

            render(D,T,E,O) ->
                Source=choose(fixed,O,origin(D,base)),
                Code=metadata(Source,[{select,true}]),
                Raw=load_part(Source,fixed,E,O),
                Original=combine(T,Raw,E,O),
                Added=#pair{name=tag,text=atom_to_list(Code)},
                #doc{attrs=Tail}=Original,
                Revised=Original#doc{attrs=[Added|Tail]},
                F=fun(Q) -> Q:finish(Revised,O) end,
                Text=visit(F,O),
                Extra=[{tag,Code}],
                emit(Text,D,done,Extra).
            origin(D,base) -> D.
            choose(fixed,O,D) -> {O,D}.
            metadata({_,invalid_code},_) -> 0;
            metadata(_,_) -> good.
            load_part({O,D},fixed,E,O) -> {E,D}.
            combine(_,_,wrong,_) -> bad;
            combine(T,{E,D},E,O) -> #doc{kind=T,attrs=[{E,D}],marker=O}.
            visit(F,_) -> F(?MODULE).
            finish(#doc{marker=O}=R,O) -> {R,O}.
            emit(Text,D,done,Extra) -> {Text,D,Extra}.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "projection_probe.erl"));
        if (!Frame("pipeline", 8) || Body("pipeline").Any(op => Opcode(op) == Swap)
            || !Frame("render", 5) || Body("package").Count(op => Opcode(op) == Swap) != 2
            || Body("route").Any(op => Opcode(op) == Allocate))
        {
            throw new InvalidOperationException(WrongDelayedRecordArguments);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }

        bool Frame(string name, int size) =>
            Body(name).Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == size);
    }

    private const string WrongCheckedListInputs = "Retire a checked list on its own edge and retain the other input across a nested producer.";

    private static void VerifyCheckedListInputs()
    {
        const string source = """
            -module(list_option).
            -export([option/2,render/1,write_pair/1,selected/2]).
            option(A,O) -> take(mode,O,if A == empty -> value; true -> format(token,[A]) end).
            format(token,[A]) -> {new,A}.
            take(mode,O,V) -> {O,V}.
            directory(root) -> get(dir).
            join(A,B) -> {A,B}.
            finish(A,B) -> {A,B}.
            reject(Code,[]) -> put(reject,Code).
            read(key,Opts) -> maps:get(key,Opts,undefined);
            read(value,Opts) -> maps:get(value,Opts,undefined).
            write_pair(D) ->
                case directory(root) of
                    List when is_list(List) ->
                        V=join(List,data),
                        finish(V,join(D,name));
                    _ -> reject(missing,[]), exit(no_source)
                end.
            selected(D,O) ->
                case read(key,O) of
                    undefined ->
                        V=case read(value,O) of
                            File when is_list(File) -> File;
                            _ -> case directory(root) of
                                List when is_list(List) -> join(List,data);
                                _ -> reject(no_file,[]), exit(no_source)
                            end
                        end,
                        finish(V,join(D,name));
                    _ -> skip
                end.
            render(O) ->
                case read(key,O) of
                    [] -> [];
                    S ->
                        V=case S of
                            undefined -> [fallback];
                            [] -> [];
                            S when is_list(S) -> S;
                            _ -> reject(bad,[]),exit(invalid)
                        end,
                        [{outer,[{k,t},{element,V},{tail,1}],[]},stop]
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "list_option.erl"));
        if (!Frame("option", 1) || !Frame("render", 0) || !Frame("write_pair", 1)
            || !Body("write_pair").Any(op => Opcode(op) == Swap)
            || Body("selected").Count(op => Opcode(op) == InitYRegisters) != 2
            || Body("selected").Count(op => Opcode(op) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongCheckedListInputs);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }

        bool Frame(string name, int size) =>
            Body(name).Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == size);
    }

    private const string WrongCheckedFoldPredicates = "Preserve short-circuit effects and check the filtered singleton tail before projecting its field.";

    private static void VerifyCheckedFoldPredicates()
    {
        const string source = """
            -module(predicate_probe).
            -export([qd_collect/5,qd_step/9,qd_check/3,qd_get/2]).
            qd_collect(Inputs,Dest,Probe,Env,Opts) ->
                Suffix = qd_default(suffix,Opts,".bin"),
                Private = qd_flag(p,Opts),
                Hidden = qd_flag(h,Opts),
                {Acc,Fault} = lists:foldl(fun(Item,{Set,Failed}) ->
                    qd_step(Item,Dest,Suffix,Env,Set,Private,Hidden,Failed,Opts)
                end,{qd_new(),false},Inputs),
                {qd_observe(Probe,Acc),Fault}.
            qd_default(_,_,D) -> D.
            qd_flag(K,Opts) -> lists:member(K,Opts).
            qd_new() -> [].
            qd_observe(K,List) -> {K,List}.
            qd_step({Expected,Data,Control},Dest,Suffix,Env,Set,Private,Hidden,Failed,Opts) ->
                Input = qd_bind(Control,Data),
                case catch {done,qd_access(Input,Env,Opts)} of
                    {done,{Id,Item}} ->
                        qd_check(Id,Expected,Input),
                        case ((not qd_a(Item)) orelse Private)
                             andalso ((not qd_b(Item)) orelse Hidden) of
                            true ->
                                Text = qd_value(Item,Opts),
                                Name = atom_to_list(Expected) ++ Suffix,
                                Details = [{kind,qd_type(Item)}],
                                qd_write(Text,Dest,Name,Details),
                                {qd_push(Id,Set),Failed};
                            false -> {Set,Failed}
                        end;
                    Problem ->
                        qd_report(failed,[Input,Problem,4]),
                        {Set,true}
                end.
            qd_bind(broken,_) -> throw(before_catch);
            qd_bind(K,V) -> {K,V}.
            qd_access({ignored,_},_,_) -> wrong;
            qd_access({raise,_},_,_) -> throw(problem);
            qd_access({recover,Item},_,_) -> throw({done,{recover,Item}});
            qd_access({K,V},_,_) -> {K,V}.
            qd_a(first) -> true;
            qd_a(_) -> false.
            qd_b(second) -> true;
            qd_b(_) -> false.
            qd_value(stop,_) -> throw(early);
            qd_value(T,_) -> T.
            qd_type(Item) -> Item.
            qd_write(Text,fail,Name,[{kind,Text}]) -> throw({write,Name});
            qd_write(Text,_,_,[{kind,Text}]) -> Text.
            qd_push(X,Set) -> [X|Set].
            qd_report(failed,[{ignored,bad},{done,wrong},4]) -> throw(branch);
            qd_report(_,_) -> ok.
            qd_check(M,M0,Arg) ->
                N = M,
                N0 = M0,
                case N of
                    [$# | _] -> done;
                    _ -> if N =/= N0 -> qd_difference(mismatch,[Arg,M]);
                            true -> done
                         end
                end,
                done.
            qd_difference(mismatch,[Arg,M]) -> throw({different,Arg,M}).
            qd_get(K,{bag,Items,_}) ->
                case qd_filter(K,Items) of
                    [{row,_,Value}] -> Value;
                    [] -> []
                end.
            qd_filter(K,[{row,K,_}=R|Rest]) -> [R|qd_filter(K,Rest)];
            qd_filter(K,[_|Rest]) -> qd_filter(K,Rest);
            qd_filter(_,[]) -> [].
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "predicate_probe.erl"));
        if (!Frame("qd_step", 11) || !Frame("qd_collect", 7) || !Frame("qd_check", 0)
            || Body("qd_get").Count(op => Opcode(op) == IsTaggedTuple) != 1
            || !Body("qd_get").Any(op => Opcode(op) == IsNil)
            || Body("qd_step").Count(op => Opcode(op) == TrimFrame) < 3)
        {
            throw new InvalidOperationException(WrongCheckedFoldPredicates);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }

        bool Frame(string name, int size) =>
            Body(name).Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == size);
    }

    private const string WrongDelayedListProducts = "Only omit pair checks for a closed input whose mapper proves the element width.";

    private static void VerifyDelayedListProducts()
    {
        const string source = """
            -module(mapped_probe).
            -export([products/1, render/1, nested/3, captured/2, run/4, unchecked/1]).
            products(Xs) -> [{first_of(X),second_of(X)} || X <- Xs].
            first_of(fail) -> erlang:error(first_failed);
            first_of(X) -> {id,X}.
            second_of(fail) -> erlang:error(second_failed);
            second_of(X) -> X.
            render(Xs) ->
                Pairs = [{first_of(X),second_of(X)} || X <- Xs],
                labels(Pairs).
            labels(Pairs) ->
                [[{node,[{text,[{ref,combine(A,B)},{other,x}],[B]}]}] || {A,B} <- Pairs].
            unchecked(Pairs) ->
                [[{node,[{text,[{ref,combine(A,B)},{other,x}],[B]}]}] || {A,B} <- Pairs].
            combine(A,B) -> {A,B}.
            captured(Xs,S) ->
                pick([X || X <- Xs],S).
            pick(Xs,S) ->
                [[marker,{item,[{ref,combine(X,S)}],[second_of(X)]}] || X <- Xs].
            nested(X,S,Z) ->
                {root,[pre,{nested,[a,{child,[X]},b] ++ S},stop,Z,done]}.
            run(Xs,K,Env,Options) ->
                T = pick_option(title,Options,default),
                C = setting(Options),
                Ps = [{first_of(X),second_of(X)} || X <- Xs],
                header(K,T),
                values(K,Ps,T,C),
                frame(K,[],T,C,Options),
                overview(K,T,Env,Options),
                finish(K,Options).
            pick_option(title,opts,default) -> title_value.
            setting(opts) -> css.
            header(key,title_value) -> ok.
            values(key,[{{id,n},n}],title_value,css) -> ok.
            frame(key,[],title_value,css,opts) -> ok.
            overview(key,title_value,env,opts) -> ok.
            finish(key,opts) -> complete.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "mapped_probe.erl"));
        if (!Frame("render", 0) || !Frame("run", 6)
            || Body("nested").Count(op => Opcode(op) == TestHeap) != 1
            || Body("-labels/1-lc$^0/1-0-").Any(op => Opcode(op) == IsTuple)
            || !Body("-unchecked/1-lc$^0/1-0-").Any(op => Opcode(op) == IsTuple))
        {
            throw new InvalidOperationException(WrongDelayedListProducts);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }

        bool Frame(string name, int size) =>
            Body(name).Any(op => Opcode(op) == Allocate && Value(Items(op, "Operands").First()) == size);
    }

    private static void VerifyFreshRecordCall()
    {
        const string source = """
            -module(call_probe).
            -export([prepare/2, guarded/1, resumed/0, resumed/1]).
            -record(cfg,{item,attrs=[],first,second,extra,flag=false,mode=regular}).

            resumed() -> ignored, catch preview(interrupt), resume_case().
            resumed(X) -> catch preview(X), resume_case(X,done).
            preview(interrupt) -> throw(rejected);
            preview(X) -> X.
            resume_case() -> continued.
            resume_case(X,Code) -> {Code,X}.

            guarded({slot,X,_}) -> guarded(X);
            guarded(X) ->
                trace_case(5,from,to,"probe",[{stage,guarded},{value,X}]),
                case inspect_case(X) of
                    _Info=#{key:=P} when is_pid(P) -> catch preview_pid(P);
                    nothing -> {missing,key}
                end.
            inspect_case(X) -> X.
            preview_pid(_) -> throw(found).

            prepare(Ctx,Opts) ->
                Req=[item],
                case fold(Opts,#cfg{},Req) of
                    {done,#cfg{item=I,attrs=A,mode=Mode}=C} ->
                        Args=(case Mode of regular -> []; Mode -> [{mode,Mode}] end) ++
                            [base,{fixed,1}|sift(Mode,A)],
                        case (catch candidate(I,Args)) of
                            {pass,X} ->
                                Y=X,
                                trace_case(3,from,to,"candidate",[{stage,candidate},C]),
                                Updated=C#cfg{first=Y,second=X},
                                case use_candidate(Ctx,Updated) of
                                    {done,Result} ->
                                        _ = confirm(X,Result),
                                        {ok,Y,Result};
                                    {fail,R} ->
                                        R2={refused,R},
                                        Error={failure,R2},
                                        trace_case(4,from,to,"refusal",[{stage,rejected},{observed,X}]),
                                        discard_case(X),
                                        Error
                                end;
                            {fail,R} ->
                                R2={candidate_error,R},
                                Error={failure,R2},
                                trace_case(4,from,to,"err",[{stage,error},C,Error]),
                                Error;
                            {'EXIT',R} ->
                                R2={exception,R},
                                Error={failure,R2},
                                trace_case(4,from,to,"exit",[{stage,exit},C,Error]),
                                Error
                        end;
                    {fail,_Reason}=Error ->
                        trace_case(4,from,to,"opts",[{stage,opts},#cfg{},Error,{opts,Opts}]),
                        Error
                end.
            fold([{K,V}|Rest],C,Required) ->
                Left=Required--[K],
                case K of
                    item -> fold(Rest,C#cfg{item=V},Left);
                    attrs when is_list(V) -> fold(Rest,C#cfg{attrs=V},Left);
                    extra when is_atom(V) -> fold(Rest,C#cfg{extra=V},Left);
                    flag when is_boolean(V) -> fold(Rest,C#cfg{flag=V},Left);
                    mode when V =:= regular orelse V =:= custom -> fold(Rest,C#cfg{mode=V},Left);
                    Bad -> {fail,{unknown,Bad}}
                end;
            fold([],C,[]) -> {done,C};
            fold([],_C,Req) -> {fail,{missing,Req}};
            fold(Bad,_C,_Req) -> {fail,{invalid,Bad}}.
            sift(custom=_Mode,A) ->
                case local_mode() of
                    {a,b} -> change_case(A);
                    _ -> A
                end;
            sift(_Mode,A) -> A.
            local_mode() -> {a,b}.
            change_case(A) -> [new|A].
            candidate(odd,_) -> {unexpected,tag};
            candidate(reject,_) -> {fail,no};
            candidate(raised,_) -> exit(reason);
            candidate(I,Args) -> {pass,{I,Args}}.
            use_candidate(odd,_) -> malformed;
            use_candidate(reject,_) -> {fail,second};
            use_candidate(_,#cfg{first=X,second=X,extra=E,flag=F}) -> {done,{X,E,F}}.
            trace_case(_,_,_,_,[{stage,guarded},{value,abrupt}]) -> throw(uncaught);
            trace_case(_,_,_,_,[{stage,candidate},#cfg{item=stop}]) -> throw(before_update);
            trace_case(_,_,_,_,_) -> ok.
            discard_case({stop_cleanup,_}) -> throw(cleanup);
            discard_case(_) -> ok.
            confirm({stop_final,_},_) -> throw(last);
            confirm(_,_) -> ok.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "call_probe.erl"));
        if (!Body("prepare").Any(op => Opcode(op) == AllocateHeap)
            || !Body("guarded").Any(op => Opcode(op) == IsPid)
            || Body("fold").Count(op => Opcode(op) == SelectValue) != 2
            || !Body("fold").Any(op => Opcode(op) == UpdateRecord)
            || !Body("resumed").Any(op => Opcode(op) == TryEnd))
        {
            throw new InvalidOperationException(WrongFreshRecordCall);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").First(item => (string)Property(item, "Name") == name);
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
        VerifyRangePlans();
        VerifyProjectedLifetimes();
        VerifyCallbackFrames();
        VerifyRecordJoins();
        VerifyBinaryRanges();
        VerifyNumericState();
        VerifyNestedTags();
        VerifyByteAlternatives();
        VerifyNestedClosures();
        VerifyTupleCaseOrder();
        VerifyGuardedJoin();
        VerifyCursorProof();
        VerifyFoldInputs();
        VerifyMixedDefinitions();
        VerifySavedArguments();
        VerifyBranchProofs();
        VerifyObservedReplies();
        VerifyPredicateClosures();
        VerifyPackedCalls();
        VerifyTraversal();
        VerifyDefaultLocations();
        VerifyDeferredRead();
        VerifyCursorDispatch();
        VerifyNativeEntries();
        VerifyReceiverSetup();
        VerifyResultCopies();
        VerifyPairedCursorRows();
        VerifySelectedCandidate();
        VerifyFilteredInputs();
        VerifyCheckedArguments();
        VerifyOrderedInputs();
        VerifyRoutePairs();
        VerifyClosedBounds();
        VerifyAtomSchedule();
        VerifyRecordSelect();
        VerifyMailProjection();
        VerifyPayloadOrder();
        VerifyTupleSources();
        VerifyMeasuredSegment();
        VerifyProtectedKeys();
        VerifyIntegerBounds();
        VerifyPredicateFallback();
        VerifyOwnerCheck();
        VerifyLengthCounter();
        VerifySizedAlternatives();
        VerifyReturningClosure();
        VerifyOrderedIntervals();
        VerifyMappedExit();
        VerifyMaskedAlternatives();
        VerifySiblingBindings();
        VerifyPairStream();
        VerifyPairContext();
        VerifyRangeFilter();
        VerifyCheckedMapTransition();
        VerifyProjectedGenerator();
        VerifyGuardedQuotient();
        VerifyProjectedListSaves();
        VerifyDelayedListSelector();
        VerifyConstrainedKeyPairs();
        VerifyMeasuredPrefix();
        VerifyCursorNumbers();
        VerifySingletonFields();
        VerifyMixedByteDispatch();
        VerifyLateModuleTail();
        VerifyDimensionColumns();
        VerifyCommandIndex();
        VerifyReplyColumns();
        VerifyCleanupValues();
        VerifyRemainderEffects();
        VerifyPrefixTails();
        VerifyRetryResult();
        VerifySavedResource();
        VerifyBufferOwnership();
        VerifyClosureSlots();
        VerifyReceiverSlots();
        VerifyCursorResume();
        VerifyCheckedMembers();
        VerifyOptionalLengths();
        VerifyNestedEventFields();
        VerifyTransferredProducts();
        VerifyPartitionRows();
        VerifyGroupedCursor();
        VerifySharedTransfer();
        VerifyReachableStack();
        VerifyInlineDepth();
        VerifyProtectedAppend();
        VerifyMovedInputTail();
        VerifySharedPrefixLeaves();
        VerifyReturningRanges();
        VerifyRetainedUpdateInput();
        VerifyForwardedReference();
        VerifyAppliedQueries();
        VerifyMapContinuation();
        VerifyForwardedLimit();
        VerifyKeyEffectArgument();
        VerifyTypedPrefixColumns();
        VerifyKeyColumns();
        VerifyCheckedStreamRows();
        VerifyNestedPairFields();
        VerifyColumnDispatch();
        VerifyPackedListSteps();
        VerifyOpenColumnShapes();
        VerifyTransformedFields();
        VerifyCapturedAlternatives();
        VerifyMappedInputColumns();
        VerifyOptionalProducts();
        VerifyProjectedPairFold();
        VerifyMapValueIntervals();
        VerifyMapResultPaths();
        VerifyCheckedMapCallbacks();
        VerifySendOperands();
        VerifyProjectedReplies();
        VerifyMailboxStateUpdates();
        VerifyProjectedMailboxEffects();
        VerifyCheckedSends();
        VerifyProtectedSetup();
        VerifyRetainedSendInputs();
        VerifyCheckedSizeOperands();
        VerifyOrderedRequestFields();
        VerifyMeasuredFieldPairs();
        VerifyLengthDrivenCursor();
        VerifyOrdinalProductFields();
        VerifyClosureArityGroups();
        VerifyCheckedCallbackRows();
        VerifyCheckedSpineInputs();
        VerifyGuardedCallInputs();
        VerifyCallbackAlternatives();
        VerifyGroupedReads();
        VerifyFallbackReplyColumns();
        VerifyAcquisitionLifetimes();
        VerifyDisjointGuardRanges();
        VerifyValidatedCallSeries();
        VerifyOrderedBranchInputs();
        VerifyCheckedHandlerCleanup();
        VerifyGuardedOptionEffects();
        VerifyRecordProbeFrames();
        VerifyCallbackTailRows();
        VerifyProtectedCursorActions();
        VerifyTaggedParameterRows();
        VerifyMapCursorCleanup();
        VerifyProtectedArgumentRows();
        VerifyProperRecursiveInputs();
        VerifyDeferredEffectRows();
        VerifyInterruptedMonitorCopies();
        VerifyMixedTagGuards();
        VerifyProjectedGuardColumns();
        VerifyPreparedArgumentPairs();
        VerifyProtectedPrefixCalls();
        VerifyClosedPredicateReturns();
        VerifyPartialCallCopies();
        VerifyDeferredLookupRoots();
        VerifyCheckedEntryUpdates();
        VerifyRelayedIndexProofs();
        VerifyConsumedListRoots();
        VerifyDisjointResponses();
        VerifyQueuedPairInputs();
        VerifyOutcomeRowFields();
        VerifyRecursiveMapInputs();
        VerifyProtectedEntryValues();
        VerifyResidualClosureNames();
        VerifyCombinedInlineOptions();
        VerifyConsArityFolds();
        VerifyParallelListArguments();
        VerifyScaledCallInputs();
        VerifyCheckedMapAlternatives();
        VerifyKeyedListGuards();
        VerifyConsHeadPaths();
        VerifyForwardedKeyColumns();
        VerifyStructuralMapProof();
        VerifyProtectedReferenceWait();
        VerifyProtectedLookupExits();
        VerifySingletonMapBranches();
        VerifyRecordFilterProjections();
        VerifyProducerBodyMatch();
        VerifyCheckedFieldEffects();
        VerifyProjectionAcrossReductions();
        VerifyNestedGeneratorKeys();
        VerifyCapturedFilterTail();
        VerifyThreadedCallArguments();
        VerifyNestedTimedArguments();
        VerifyFiniteCallAlternatives();
        VerifyTerminalFrameEdges();
        VerifyRetainedReplyArguments();
        VerifyRetainedMailboxFields();
        VerifyNestedListLifetimes();
        VerifyClampedRangeEffects();
        VerifyRelayedCleanupCalls();
        VerifyStreamProducerDispatch();
        VerifyRecoverableProducerDispatch();
        VerifyProjectedPairEffects();
        VerifyIntersectingColumns();
        VerifyCapturedPairEffects();
        VerifySelectedLinearRows();
        VerifyDeferredNestedUpdates();
        VerifyProductDispatch();
        VerifyProtectedAritySelection();
        VerifyCaughtRecordAccess();
        VerifyRecordGuardForwarding();
        VerifyCaughtProductLookup();
        VerifySharedMembershipResults();
        VerifyFreshRecordCall();
        VerifyGuardedTypeFacts();
        VerifyProductFrames();
        VerifyPositionedScalars();
        VerifyClosedScalarDomains();
        VerifyCapturedWidths();
        VerifyPrivateEntryBounds();
        VerifyOrderedScanBounds();
        VerifyProjectedPairCalls();
        VerifyClosedScanState();
        VerifyProjectedProductCases();
        VerifyRetiredStackArgument();
        VerifyEntryClosureArguments();
        VerifyNestedRowLoops();
        VerifyCapturedFilterFrames();
        VerifyTailCopyCycles();
        VerifyRecordFoldAlternatives();
        VerifyRecordMapFold();
        VerifyStackCallOrder();
        VerifyPairCapture();
        VerifyShortResults();
        VerifyPreTrimOrder();
        VerifyRecordTransfers();
        VerifyComparisonEffects();
        VerifyConsDelivery();
        VerifyCallbackPipeline();
        VerifyFoldCleanup();
        VerifyPartitionedReplies();
        VerifySavedInputs();
        VerifyOutgoingTuples();
        VerifyProjectedFieldPlans();
        VerifyTaggedTransfers();
        VerifyCaughtPairSlots();
        VerifyNumberedListFrames();
        VerifyForwardedRecord();
        VerifyGuardedDispatch();
        VerifyCaughtFold();
        VerifyMeasuredProducts();
        VerifyGuardSizes();
        VerifyClampedSizes();
        VerifyDefaultTransfer();
        VerifyMeasuredPairs();
        VerifySizedSuffix();
        VerifySharedSuffix();
        VerifyNestedTransfers();
        VerifyVariantMaps();
        VerifyProtectedEffects();
        VerifyStateRows();
        VerifyPacketChoices();
        VerifyChoiceDomain();
        VerifyDeferredCalls();
        VerifyCountedTransfer();
        VerifyProjectedDispatch();
        VerifyTimedRequest();
        VerifyGuardedStream();
        VerifyContinuationRows();
        VerifyCallbackOptions();
        VerifyChunkScan();
        VerifyBranchValues();
        VerifyCallConstructors();
        VerifyConstructedRoots();
        VerifyRoutedFieldUpdates();
        VerifyStagedRecordUpdates();
        VerifyListColumns();
        VerifyTaggedPairLifetime();
        VerifyReceiveColumnLifetimes();
        VerifyGuardedEffectRoots();
        VerifyNestedVariantRows();
        VerifyFieldUseOrder();
        VerifySpawnWaitLifetimes();
        VerifyProtectedIdentity();
        VerifyReceiveRoutes();
        VerifyVariantContinuations();
        VerifyCapturedReductions();
        VerifyListApplyAlternatives();
        VerifyDelayedInputProducts();
        VerifyCheckedCarriers();
        VerifyCountedTails();
        VerifyTaggedUpdates();
        VerifyOptionRows();
        VerifyMonitoredReturn();
        VerifySignalChoices();
        VerifyProtectedChoices();
        VerifyRecordExit();
        VerifyLookupResult();
        VerifyCheckedInit();
        VerifyStateDispatch();
        VerifyScanNames();
        VerifyNestedCursor();
        VerifyResultFlows();
        VerifyTaggedStream();
        VerifyCallbackTable();
        VerifyJoinedPaths();
        VerifyBoundCalls();
        VerifyTakeEdges();
        VerifyStateProducts();
        VerifyUniqueAccumulator();
        VerifyFoldRemainder();
        VerifyCachedRecord();
        VerifyTreeFold();
        VerifyRecordReturn();
        VerifyDepthWalk();
        VerifyReportedWalk();
        VerifyScopeVisit();
        VerifyTupleFields();
        VerifyTrimCycle();
        VerifyPairViews();
        VerifyKeyViews();
        VerifySelectedViews();
        VerifySpawnWait();
        VerifyRoutedFields();
        VerifyRowStack();
        VerifyFieldKeys();
        VerifyTaggedOutputs();
        VerifyRecordPath();
        VerifyFunPaths();
        VerifyScanChoices();
        VerifyCheckedFlow();
        VerifyEventText();
        VerifyMatchRows();
        VerifyListOffsets();
        VerifyLevelValue();
        VerifyIndexFields();
        VerifyCaughtSelection();
        VerifyShiftCursor();
        VerifyBitRows();
        VerifyAppendRows();
        VerifyZippedCatches();
        VerifyInlineGenerators();
        VerifyBitsLoop();
        VerifyProtectedArgs();
        VerifyFoldBytes();
        VerifySliceRows();
        VerifySliceGuard();
        VerifyCaughtRows();
        VerifyTaggedContinuations();
        VerifyDigits();
        VerifySelectedPath();
        VerifyCombinedFailureOrder();
        VerifyDelayedRecordArguments();
        VerifyCheckedListInputs();
        VerifyCheckedFoldPredicates();
        VerifyDelayedListProducts();
        VerifyClosureStreams();
        VerifyProductCallers();
        VerifyFoldProjection();
        VerifyCursorProofs();
        VerifyForwardedFlags();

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
