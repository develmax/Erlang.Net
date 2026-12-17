-module(mailbox_projection).
-export([ask/1,combine/2,retain/1,unguarded/1]).
ask(Item) when is_atom(Item) ->
    Ref = make_ref(),
    fixture_worker ! {ask, Item, self(), Ref},
    receive {done, ask, Reply, Ref} -> Reply end.
combine(K,V) ->
    Ref = make_ref(),
    fixture_worker ! {join, {K,V}, self(), Ref},
    receive {done, join, Reply, Ref} -> Reply end.
retain(Item) ->
    Ref = make_ref(),
    fixture_worker ! {keep, Item, self(), Ref},
    receive {done, keep, Item, Ref} -> Item end.
unguarded(Item) ->
    Ref = make_ref(),
    fixture_worker ! {loose, Item, self(), Ref},
    receive {done, loose, Reply, _} -> Reply end.
