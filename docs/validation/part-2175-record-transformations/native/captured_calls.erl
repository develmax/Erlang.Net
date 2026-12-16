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
