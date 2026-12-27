-module(receive_cost).
-export([run/1, sample/1, fresh/3,child/2]).

sample(K) ->
    Parent=self(),
    {P,M}=spawn_monitor(fun() -> Parent ! {self(),run(K)} end),
    receive
        {P,V} -> receive {'DOWN',M,process,P,normal} -> V after 10000 -> exit(no_down) end;
        {'DOWN',M,process,P,R} -> exit(R)
    after 30000 -> exit(missing)
    end.

run({self,N,Fields}) ->
    fill(N),
    {reductions,A}=process_info(self(),reductions),
    _=process_info(self(),Fields),
    {reductions,B}=process_info(self(),reductions),
    {B-A};
run({scan,N,Match}) ->
    fill(N),
    case Match of yes -> self() ! seen; no -> ok end,
    {reductions,A}=process_info(self(),reductions),
    T=receive seen -> yes after 0 -> no end,
    {reductions,B}=process_info(self(),reductions),
    {B-A,T};
run({new,Route,N}) ->
    Me=self(),
    {P,M}=case Route of
        mfa -> spawn_monitor(?MODULE,fresh,[Me,plain,N]);
        enabled -> spawn_monitor(?MODULE,fresh,[Me,true,N]);
        disabled -> spawn_monitor(?MODULE,fresh,[Me,false,N]);
        callback -> spawn_monitor(fun() -> fresh(Me,plain,N) end)
    end,
    receive {P,V} ->
        receive {'DOWN',M,process,P,normal} -> {V} after 10000 -> exit(no_down) end
    after 10000 -> exit(expired) end;
run({remote,Flag}) ->
    P=spawn(?MODULE,child,[self(),Flag]),
    receive ready -> ok after 10000 -> exit(no_ready) end,
    try
        {reductions,A}=process_info(P,reductions),
        {reductions,B}=process_info(P,reductions),
        {backtrace,_}=process_info(P,backtrace),
        {reductions,C}=process_info(P,reductions),
        [{backtrace,_},{reductions,D}]=process_info(P,[backtrace,reductions]),
        [{messages,_},{reductions,E}]=process_info(P,[messages,reductions]),
        {reductions,F}=process_info(P,reductions),
        [{status,_},{reductions,G}]=process_info(P,[status,reductions]),
        {A,B,C,D,E,F,G}
    after P ! stop end.

fill(0) -> ok;
fill(N) -> self() ! ignored, put(N,val), fill(N-1).

fresh(P,Mode,N) ->
    {reductions,A} = process_info(self(),reductions),
    true = erlang:bump_reductions(N),
    {reductions,B} = process_info(self(),reductions),
    case Mode of plain -> ok; _ -> process_flag(sensitive, Mode) end,
    {reductions,C} = process_info(self(),reductions),
    P ! {self(), {A,B,C}}.

child(P,Mode) ->
    case Mode of
        empty -> ok;
        message -> self() ! ignored;
        enabled -> process_flag(sensitive,true);
        hidden -> self() ! ignored, process_flag(sensitive,true);
        visible -> self() ! ignored, process_flag(sensitive,false)
    end,
    P ! ready,
    receive stop -> ok end.
