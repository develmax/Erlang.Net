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
