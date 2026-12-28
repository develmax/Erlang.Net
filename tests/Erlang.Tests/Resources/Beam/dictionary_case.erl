-module(dictionary_case).
-export([run/1]).

run(Kind) ->
    [] = erase(),
    Step = fun(N) -> key(Kind, N) end,
    a(1, Step),
    First = sample(),
    true = garbage_collect(),
    Changes = replace(1, Step),
    Middle = sample(),
    true = garbage_collect(),
    Deleted = drop(1, Step),
    Last = sample(),
    true = garbage_collect(),
    All = erase(),
    true = garbage_collect(),
    {First,Changes,Middle,Deleted,Last,All,sample()}.

key(small, N) -> N;
key(reverse, N) -> 1 - N;
key(collision, N) -> (N - 7) * 256;
key(lists, N) -> [N, 42, N rem 7];
key(tuple, N) -> {N rem 10, N};
key(large, N) -> (N bsl 128) + 17;
key(binary, N) -> <<N:32>>;
key(mixed, N) when N rem 2 =:= 0 -> float(N div 2);
key(mixed, N) -> (N+1) div 2.

a(41, _) -> ok;
a(N, F) -> undefined = put(F(N), N rem 3), a(N+1,F).

replace(41, _) -> [];
replace(N,F) ->
    K = F(N),
    Old = put(K, -N),
    Old2 = put(K, {N, N+1}),
    Old3 = put(K, 2),
    [{Old,Old2,Old3,get(K)}|replace(N+1,F)].

drop(35,_) -> [];
drop(N,F) ->
    K = F(N),
    Old = erase(K),
    undefined = get(K),
    [Old|drop(N+1,F)].

sample() ->
    {get(), get_keys(), get_keys(2), process_info(self(),dictionary)}.
