%% The same list operations sit beneath generated and original callers.
%% Probe the primitive managed dependency independently of those callers.
key_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Image = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam"),
    {lists,Image,_} = code:get_object_code(lists),
    Entries = [{keydelete,3},{keytake,3},{keyreplace,4},{keystore,4}],
    true = lists:all(fun(FA) -> lists:member(FA,lists:module_info(exports)) end,Entries),
    Data = [[a,b,c|tail],[{key}|tail],[other,{key},{key}|tail],bad,[],[{key}],[{},a,{key,1}],
            [{key,1},{key,1.0},{1,other}], [{1,2},{3,4},{5,6}], [{x,1},{y,2}], [a,b,c]],
    Cases = [begin
        Args = [Key,N,Items] ++ Replacement,
        {F,Args,call(lists,F,Args)}
    end || {F,A} <- Entries, Key <- [key,1,1.0,other], N <- [0,1,2,3,1.0,bad,1 bsl 90],
           Items <- Data, Replacement <- case A of 3 -> [[]]; 4 -> [[{new,1}],[{}],[bad]] end],
    Path = filename:join(Output,"keys.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({hash(Image),Cases},[{minor_version,2}])),
    io:format("~p list key calls, ~p exceptions~n",
              [length(Cases),length([E || {_,_,{exception,_,_,_} = E} <- Cases])]).

%% Prefix tests cover both immediate rejection and the exact remaining
%% arguments after a shared prefix. A nonmatching head can skip a bad tail.
prefix_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Image = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam"),
    {lists,Image,_} = code:get_object_code(lists),
    true = lists:member({prefix,2},lists:module_info(exports)),
    Values = [[],bad,1,1.0,[a],[b],[a,b],[a,b,c],[a|tail],[a,b|tail],[b|tail],
        [1],[1.0],[1|tail],[1.0|tail],[#{}],[{a}],[<<3:3>>],{},#{},<<1:2>>],
    Cases = [{prefix,[Left,Right],call(lists,prefix,[Left,Right])}
             || Left <- Values, Right <- Values],
    Path = filename:join(Output,"prefix.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({hash(Image),Cases},[{minor_version,2}])),
    io:format("~p list prefix calls, ~p exceptions~n",
              [length(Cases),length([E || {_,_,{exception,_,_,_} = E} <- Cases])]).

%% The suffix length calls have a specified left-to-right evaluation order.
%% foreach rejects invalid funs before moving into its tail-recursive helper.
tails_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Image = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam"),
    {lists,Image,_} = code:get_object_code(lists),
    true = lists:all(fun(FA) -> lists:member(FA,lists:module_info(exports)) end,[{suffix,2},{foreach,2}]),
    Values = [[],bad,1,1.0,[a],[a,b],[a|tail],[a,b|tail],[b|tail],[1],[1.0],[1|tail],[1.0|tail],
              [#{}],[{a}],[<<3:3>>],{},#{},<<1:2>>,[-1,2,3],[{a},{b}|tail],[{a},b]],
    Callbacks = [fun erlang:abs/1,fun erlang:tuple_size/1,fun erlang:tuple_to_list/1,
                 fun erlang:max/2,invalid,[]],
    Cases = [{suffix,[Left,Right],call(lists,suffix,[Left,Right])}
             || Left <- Values, Right <- Values] ++
            [{foreach,[F,V],call(lists,foreach,[F,V])} || F <- Callbacks,V <- Values],
    Path = filename:join(Output,"tails.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({hash(Image),Cases},[{minor_version,2}])),
    io:format("~p list tails calls, ~p exceptions~n",
              [length(Cases),length([E || {_,_,{exception,_,_,_} = E} <- Cases])]).
