-module(slice_cost).
-export([run/1,start/3]).

run({Op,N}) ->
    {P,M}=spawn_monitor(?MODULE,start,[self(),Op,N]),
    receive
        {P,V} -> receive {'DOWN',M,process,P,normal} -> V after 10000 -> exit(no_down) end;
        {'DOWN',M,process,P,R} -> exit(R)
    after 10000 -> exit(expired)
    end.

start(P,Op,N) ->
    true=erlang:bump_reductions(N),
    A=case Op of
        light -> true=is_process_alive(P), sample();
        send -> P ! ignored, sample();
        entry -> sample();
        return -> ok=short(), sample();
        heavy -> {status,running}=process_info(self(),status), sample();
        store -> put(key,val), sample();
        double -> true=erlang:bump_reductions(0), sample();
        sensitive -> process_flag(sensitive,true), sample()
    end,
    P ! {self(),{A}}.

short() -> ok.
sample() ->
    {reductions,V}=process_info(self(),reductions), V.
