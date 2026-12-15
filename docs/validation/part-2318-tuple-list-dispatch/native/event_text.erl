-module(event_text).
-record(entry,{a,b,c,d,e}).
-export([render/3]).
render(ev,{invoke,{tag,walk,[_,_,_,[#entry{c=C,d=D}|_]]}},S) ->
    {io_lib:format("~p ~p",[C,D]),S};
render(ev,{invoke,{tag,read,[A,B]}},S) ->
    {io_lib:format("~P ~P",[A,9,B,9]),S};
render(ev,{invoke,{tag,find,[A,B|_]}},S) ->
    {io_lib:format("~W ~W",[A,6,B,6]),S};
render(ev,{completed,{tag,read,2},R},S) ->
    {io_lib:format("~p",[R]),S}.
