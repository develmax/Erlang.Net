-module(shared_dispatch).
-export([classify/1,value/1,check/1,choose/0,read/0]).
-record(item,{version,kind,payload}).
classify(Input) ->
    case ?MODULE:value(Input) of
        {found,#item{kind = first}} -> first;
        {found,#item{kind = second}} -> alternate;
        {found,#item{}} ->
            case ?MODULE:check(Input) of
                true -> first;
                false -> alternate
            end;
        {absent,_} -> missing
    end.
value({packet,Value,_}) -> Value.
check({packet,_,Check}) -> Check.
choose() ->
    Fallback = {problem,empty},
    case ?MODULE:read() of
        {group, alpha} -> use(a(),Fallback);
        {group, beta} -> use(b(),Fallback);
        {group, gamma} -> use(b(),Fallback);
        {other, _} -> b();
        {group, fourth} -> a();
        Value -> {problem,{unknown,Value}}
    end.
a() -> aa.
b() -> bb.
use(A,B) -> {A,B}.
read() -> get(choice).
