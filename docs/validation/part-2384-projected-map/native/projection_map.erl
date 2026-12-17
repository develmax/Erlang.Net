-module(projection_map).
-export([describe/2]).
describe(Key,[{_A,_B,_C,Info}|_]) ->
    Details = proplists:get_value(details,Info,#{}),
    Code = maps:get(code,Details,missing),
    Message = case Code of
        invalid -> "not valid";
        absent -> "not present";
        {type,Type} -> io_lib:format("type ~p",[Type]);
        {argument,Arg} -> io_lib:format("value ~p",[Arg]);
        {argument,Count,_Data} -> io_lib:format("count ~B",[Count])
    end,
    #{description => io_lib:format("~s",[Message]),
      label => io_lib:format("~p: ~p",[?MODULE,Key])}.
