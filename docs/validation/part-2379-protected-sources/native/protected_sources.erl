-module(protected_sources).
-export([read/1,reduce/1]).
read(Source) when is_list(Source); is_binary(Source) ->
    try
        {got,Bytes} = fetch(Source),
        done = check(Bytes)
    catch _:_Reason ->
        {ignored,failed}
    end.
fetch(<<>>) -> missing;
fetch(Path) -> {got,Path}.
check([1]) -> done;
check(<<1>>) -> done;
check([2]) -> rejected;
check(_) -> error(bad).
reduce(Input) ->
    try
        Sum = fun(N,Acc) -> N + Acc end,
        Result = lists:foldl(Sum,0,lists:reverse(Input)),
        wrap(Result)
    catch _:Reason ->
        {failed,Reason}
    end.
wrap(Result) -> {sum,Result}.
