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
