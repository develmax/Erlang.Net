-module(projected_calls).
-export([lookup/1,finish/2]).
-record(ctx,{id,mode,name}).
lookup(X) ->
    case get_item(X) of
        {found,P} ->
            note(key(open,X), "opened", [P], 8),
            case value(P) of
                {bad,{closed,P,absent}} -> {bad,removed};
                Any -> Any
            end;
        Other -> Other
    end.
finish(X,S) ->
    case S#ctx.mode of
        left ->
            note(key(a,S#ctx.name),"left",[X],5),
            erlang:erase(X);
        right ->
            note(key(b,S#ctx.name),"right",[X],7),
            value(X)
    end.
get_item(X) -> erlang:get(X).
value(X) -> erlang:get(X).
key(K,T) -> {K,T}.
note(Key,Format,Values,T) -> put(latest,{Key,Format,Values,T}).
