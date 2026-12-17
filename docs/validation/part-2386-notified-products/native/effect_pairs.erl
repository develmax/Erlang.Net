-module(effect_pairs).
-export([combine/4,checked/4,prepare/2,seed/0,finish/2]).
combine(Key,Owner,Id,State) ->
    Choice = ?MODULE:prepare(Key,start),
    Ticket = update(beginning,Owner,Id,initial),
    case Choice of
        false ->
            _ = update(next,Owner,Id,Ticket),
            {skipped,State};
        true ->
            {Action,NewState} = build(?MODULE:seed(),Key,a,State),
            _ = update(next,Owner,Id,Ticket),
            {?MODULE:finish(Key,Action),NewState}
    end.
checked(Key,Owner,Id,State) ->
    Choice = ?MODULE:prepare(Key,start),
    Ticket = update(beginning,Owner,Id,initial),
    case Choice of
        false ->
            _ = update(next,Owner,Id,Ticket),
            {{a,b},State};
        true ->
            {Action,NewState} = build(?MODULE:seed(),Key,b,State),
            _ = update(next,Owner,Id,Ticket),
            ok = ?MODULE:finish(Key,done),
            {{complete,Action},NewState}
    end.
prepare(K,start) -> K.
update(Event,Owner,Id,Previous) -> put(Event,{Owner,Id,Previous}).
seed() -> 42.
build(Seed,Key,How,State) -> {{Seed,Key,How},[done|State]}.
finish(_,done) -> get(reply);
finish(_,Action) -> Action.
