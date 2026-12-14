-module(reply_entry).
-export([relay/1, exact/1, reordered/1, request/2, notify/3, retry/0, reject/0]).
relay(Input) ->
    Text = atom_to_list(node()),
    Pair = combine(marker,Text),
    finish(Input,Pair,[],self()).
combine(A,B) -> {A,B}.
finish(A,B,C,P) -> {A,B,C,P}.

exact([A,B,C]) ->
    true,
    package(first,last,[A,B,C]).
reordered([A,B,C]) -> package(first,last,[B,A,C]).
package(K,T,L) -> {K,T,L}.

request(A,B) ->
    deliver(answer,value,[self(),A,B]),
    receive {answer,Result} -> Result end.
deliver(_,_,[_,fail,_]) -> throw(no_reply);
deliver(Tag,Key,[P,A,B]) when P =:= self() -> P ! {Tag,{Key,A,B}}.

notify(To,plain,P) when is_pid(P) ->
    To ! {done,{local,node(P)}};
notify(To,Q,P) when is_pid(Q), is_pid(P) ->
    prepare(check,ok),
    inspect(Q),
    inspect(P),
    To ! {sent,{via,node(P)}},
    combine(Q,P).
prepare(X,Y) -> {X,Y}.
inspect(P) -> is_pid(P).

retry() -> attempt(0).
reject() -> attempt(9).
attempt(I) ->
    K = unwrap(package_key([index,I])),
    case catch submit(K,self()) of
        accepted -> K;
        {'EXIT',{busy,_}} -> attempt(I+1)
    end.
package_key([index,N]) -> {entry,N}.
unwrap({entry,N}) -> N.
submit(0,_) -> erlang:error(busy);
submit(1,_) -> accepted;
submit(_,_) -> throw(unexpected).
