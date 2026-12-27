#!/usr/bin/env escript
%% SPDX-License-Identifier: Apache-2.0
%%! +S 2:2 +A 2
-mode(compile).

main([Path]) ->
    Result = [{Mode,episode(Mode)} || Mode <- [compress,inflate,closed,orphan]],
    file:write_file(Path,term_to_binary(Result,[deterministic]),[exclusive]).

attempt(F) ->
    try F()
    catch Class:Reason -> {exception,Class,Reason}
    end.

payload() -> binary:copy(<<"repeated bytes",255,0>>,1300).

episode(Mode) ->
    Parent = self(),
    {Child,Monitor} = spawn_monitor(fun() -> owner(Parent,Mode) end),
    {Stream,Encoded,First} = receive {ready,Z,Raw,Data} -> {Z,Raw,Data} end,
    Denied = attempt(fun() -> zlib:close(Stream) end),
    Child ! proceed,
    {Transfer,Lost} = receive {sent,Status,After} -> {Status,After} end,
    receive {'DOWN',Monitor,process,Child,normal} -> ok end,
    true = erlang:garbage_collect(),
    Stream = binary_to_term(Encoded),
    Rest = case Mode of
        compress ->
            Last = zlib:deflate(Stream,<<"tail">>,finish),
            Plain = zlib:gunzip([First,Last]),
            true = (Plain == <<(payload())/binary,"tail">>),
            {Last,zlib:deflateEnd(Stream)};
        inflate ->
            {finished,Last} = zlib:safeInflate(Stream,[]),
            true = (payload() == iolist_to_binary([First,Last])),
            {Last,zlib:inflateEnd(Stream)};
        closed -> attempt(fun() -> zlib:inflateInit(Stream) end);
        orphan -> attempt(fun() -> zlib:inflateReset(Stream) end)
    end,
    {Denied,Transfer,Lost,First,Rest,attempt(fun() -> zlib:close(Stream) end)}.

owner(Parent,Mode) ->
    Stream = zlib:open(),
    First = case Mode of
        compress ->
            ok = zlib:deflateInit(Stream,default,deflated,31,8,default),
            zlib:deflate(Stream,payload());
        inflate ->
            ok = zlib:inflateInit(Stream),
            {continue,Bytes} = zlib:safeInflate(Stream,zlib:compress(payload())),
            Bytes;
        closed -> zlib:close(Stream);
        orphan -> zlib:inflateInit(Stream)
    end,
    true = erlang:garbage_collect(),
    Parent ! {ready,Stream,term_to_binary(Stream),First},
    receive proceed -> ok end,
    case Mode of
        orphan -> Parent ! {sent,absent,zlib:inflateReset(Stream)};
        _ ->
            Result = zlib:set_controlling_process(Stream,Parent),
            Lost = attempt(fun() -> zlib:close(Stream) end),
            Parent ! {sent,Result,Lost}
    end.
