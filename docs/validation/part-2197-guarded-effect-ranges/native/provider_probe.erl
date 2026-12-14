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
