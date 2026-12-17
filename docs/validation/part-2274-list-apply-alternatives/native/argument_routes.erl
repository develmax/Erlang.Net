-module(argument_routes).
-export([relay/3,select/2]).
relay(false, _, _) -> ignored;
relay(Node, Item, {M,F,A}) ->
    apply(M,F,[Node,service,run,[Item]|A]);
relay(Node, Item, Opts) ->
    spawn_opt(Node,service,run,[Item],Opts).
select([Key,_,_,Value],#{allow := Keys}) ->
    lists:member(Key,Keys) andalso resolve(Value);
select([_,_,_,Value],_) ->
    resolve(Value);
select(_,_) -> false.
resolve(X) -> {ok,X}.
