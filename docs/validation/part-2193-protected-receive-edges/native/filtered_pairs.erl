-module(filtered_pairs).
-export([select/1, single/1, route/4, malformed/1]).
-record(cell,{label,amount}).
-record(query,{label,amount}).

rows(normal) ->
    [malformed,{{link,{cell,blue,2}},one,live,a},
     {{link,{cell,blue,3}},two,live,b},{{link,{other,blue,2}},wrong,live,c},
     {{link,short},tiny,live,d},{{link,{cell,blue,2}},hidden,dead,e}];
rows(bad) -> [ignored|broken].

select(#query{label=L,amount=N}) ->
    [{Id,C} || {{link,C},Id,live,_} <- rows(normal),
               L == all orelse C#cell.label == L,
               N == all orelse C#cell.amount == N].

malformed(#query{label=L,amount=N}) ->
    [{Id,C} || {{link,C},Id,live,_} <- rows(bad),
               L == all orelse C#cell.label == L,
               N == all orelse C#cell.amount == N].

single(Q) ->
    case select(Q) of
        [{Id,Cell}] -> {hit,{Id,Cell}};
        [] -> {miss,empty};
        [_,_|_] -> {miss,several}
    end.

resolve(Q,Default) ->
    case single(Q) of
        {hit,{Id,_Cell}} -> {hit,Id};
        {miss,empty} -> use_default(Q,Default);
        {miss,Reason} -> {miss,Reason}
    end.

use_default(_,unavailable) -> absent;
use_default(_,Default) -> {hit,Default}.

route(Mode=direct,_,Arg,Opt) ->
    finish(Mode,base,raw,Arg,Opt);
route(Mode=lookup,Q=#query{},Arg,Opt) ->
    case resolve(Q,Opt) of
        {hit,Id} -> finish(Mode,Id,found,Arg,Opt);
        Other -> Other
    end.

finish(M,Id,K,A,O) -> {M,Id,K,A,O}.
