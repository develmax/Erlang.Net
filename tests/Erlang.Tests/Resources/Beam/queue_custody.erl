-module(queue_custody).
-export([run/0]).

run() ->
    Ref = make_ref(),
    Node = 'visible_peer@localhost',
    Bytes = <<5:8, 0:2048>>,
    Payload = {Ref, Bytes, [Ref,Node]},
    Suffix = [Ref, 2],
    Rear = [Payload,Payload|Suffix],
    Front = [Payload|Suffix],
    Q = queue:in(Payload, {Rear,Front}),
    true = erlang:garbage_collect(),
    {Added, Unchanged} = Q,
    {{value,Removed},{Remaining,Rest}} = queue:out(Q),
    true = erlang:garbage_collect(),
    {Ref,Bytes,[Ref,Node]} = Removed,
    {Added, Unchanged} = Q,
    {erts_debug:same(Payload, hd(Added)),
     erts_debug:same(Rear, tl(Added)),
     erts_debug:same(Front, Unchanged),
     erts_debug:same(Payload, Removed),
     erts_debug:same(Added, Remaining),
     erts_debug:same(Suffix, Rest)}.
