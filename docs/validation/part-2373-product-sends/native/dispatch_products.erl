-module(dispatch_products).
-export([route/5,guarded/5]).
route(Key,To,read,Ref,S) ->
    {Value,State} = read_one(Key,To,Ref,S),
    To ! {item,Value,Ref},
    State;
route(Key,To,write,Ref,S) ->
    {Value,State} = write_one(Key,To,Ref,S),
    To ! {item,Value,Ref},
    State;
route(_,_,_,_,S) -> S.
guarded(Key,To,read,Ref,S) ->
    {Value,State} = maybe_one(Key,To,Ref,S),
    To ! {item,Value,Ref},
    State;
guarded(Key,To,write,Ref,S) ->
    {Value,State} = write_one(Key,To,Ref,S),
    To ! {item,Value,Ref},
    State;
guarded(_,_,_,_,S) -> S.
read_one(Key,To,Ref,S) -> put(observed,{To,Ref}), {{found,Key},S}.
write_one(Key,To,Ref,S) -> put(observed,{To,Ref}), {Key,{new,S}}.
maybe_one(stop,_,_,_) -> stopped;
maybe_one(Key,To,Ref,S) -> read_one(Key,To,Ref,S).
