-module(reply_paths).
-export([push/2,pull/2,unsafe_pull/2]).
-record(req,{type,id}).
-define(LIM, (1 bsl 9)).
-define(B(N), is_integer(N), N >= -?LIM, N < ?LIM).
push(#req{type=sample,id=Id},Tail) ->
    case ask(Id,[11|Tail]) of
        {found,_} -> sent;
        Rest -> Rest
    end.
pull(#req{type=sample,id=Id},N) when is_integer(N), N >= 0 ->
    if ?B(N) ->
            Packet = <<33,N:16>>,
            case ask(Id,Packet) of
                {found,{0,_}} when N =/= 0 -> empty;
                {found,{_,R}} -> {data,R};
                {failed,transient} ->
                    erlang:garbage_collect(),
                    case ask(Id,Packet) of
                        {found,{0,_}} when N =/= 0 -> empty;
                        {found,{_,R}} -> {data,R};
                        Miss -> Miss
                    end;
                Miss -> Miss
            end;
       true -> range
    end.
ask(a,_) -> {found,{0,x}};
ask(b,_) -> {found,{2,y}};
ask(c,_) -> {found,[]};
ask(d,_) -> {failed,transient};
ask(e,_) -> {failed,permanent};
ask(_,_) -> none.
unsafe_pull(#req{type=sample,id=Id},N) when is_integer(N), N >= 0 ->
    if ?B(N) ->
            Packet = <<33,N:16>>,
            case other(Id,Packet) of
                {found,{0,_}} when N =/= 0 -> empty;
                {found,{_,R}} -> {data,R};
                {failed,transient} ->
                    erlang:garbage_collect(),
                    case other(Id,Packet) of
                        {found,{0,_}} when N =/= 0 -> empty;
                        {found,{_,R}} -> {data,R};
                        Miss -> Miss
                    end;
                Miss -> Miss
            end;
       true -> range
    end.
other(a,_) -> {found,{1,a}};
other(b,_) -> {third,transient};
other(c,_) -> {found};
other(d,_) -> {failed,transient};
other(_,_) -> none.
