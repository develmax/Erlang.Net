-module(request_fields).
-export([lookup_item/2, read_part/3, checked_part/3, project_send/2]).
-record(request_row,{key,value,flags}).
-record(list_request,{}).
-record(item,{id,label}).

read_part(Key,Value,Options) ->
    Context = proplists:get_value(context,Options,[]),
    Flags = 1 bor 8,
    Request = #request_row{key=Key,value=Value,flags=Flags},
    Response = ?MODULE:project_send(Request,Context),
    {reply,{part,_,Data}} = Response,
    Data.

checked_part(Key,Value,Options) ->
    Context = proplists:get_value(context,Options,[]),
    Flags = 1 bor 8,
    Request = #request_row{key=Key,value=Value,flags=Flags},
    Response = ?MODULE:project_send(Request,Context),
    {reply,{part,_,Key}} = Response,
    Key.

project_send(Request,Context) ->
    put(request_trace,{Request,Context}),
    get(project_reply).

matches_item(#item{label=Label},Name) -> Label =:= Name.

lookup_item(Kind,Options) ->
    Context = proplists:get_value(context,Options,[]),
    Request = #list_request{},
    Response = ?MODULE:project_send(Request,Context),
    {entries,Rows} = Response,
    Name = atom_to_list(Kind),
    Hits = lists:filter(fun(Row) -> matches_item(Row,Name) end,Rows),
    case Hits of
        [#item{id=Id}|_Other] -> {found,{id,Id}};
        _ -> {missing,entry}
    end.
