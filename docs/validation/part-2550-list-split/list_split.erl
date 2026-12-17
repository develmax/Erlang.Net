-module(list_split).
-export([read/1,pair/1,tag/1,keep/1]).
read(S) -> {ok,[Value]} = wrap(S), Value.
wrap(X) -> {ok,X}.
pair(S) -> case lists:reverse(S) of [{_,Value}] -> Value; _ -> 0 end.
tag(S) -> case lists:reverse(S) of [{item,_,Value}] -> {ok,Value}; _ -> error end.
keep([Head]=Whole) -> {Head,Whole};
keep(Other) -> Other.
