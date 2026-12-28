#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Output]) ->
    "17.1.4" = erlang:system_info(version),
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    erlang:system_flag(backtrace_depth,8),
    {lists,Bytes,_} = code:get_object_code(lists),
    <<"8941092DC34F0470CD404979E1890DF514D83F2EEB3B0AA8A276553E76471262">> = Digest =
        binary:encode_hex(crypto:hash(sha256,Bytes)),
    {ok,{lists,[{exports,Exports},{locals,Locals}]}} = beam_lib:chunks(Bytes,[exports,locals]),
    true = lists:member({sublist,2},Exports),
    true = lists:member({sublist,3},Exports),
    true = lists:member({sublist_2,2},Locals),
    Width = 1 bsl 130,
    Lengths = [-Width,-1,0,1,2,3,4,5,Width,1.0,0.0,invalid,[],{},#{},<<1>>],
    Starts = [-Width,-1,0,1,2,3,4,5,Width,1.0,0.0,bad,[],{}],
    Lists = [[],bad,{},0,#{},<<1:7>>,[a],[a,b],[a,b,c],[a|bad],[a,b|bad],[a,b,c|bad],
             [1.0|<<>>],[[]|{}],[head|#{}],lists:duplicate(24,a),lists:duplicate(24,b) ++ bad],
    Inputs = [[L,N] || L <- Lists,N <- Lengths] ++
             [[L,S,N] || L <- Lists,S <- Starts,N <- Lengths],
    Rows = [{sublist,Args,observe(Args)} || Args <- Inputs],
    Rows = lists:uniq(Rows),
    Groups = lists:foldl(fun({_,_,R},Counts) ->
        maps:update_with(category(R),fun(N) -> N+1 end,1,Counts)
    end,#{},Rows),
    4080 = length(Rows),
    #{value := 453,guard := 164,start := 3365,helper := 98} = Groups,
    Cases = term_to_binary({Digest,Rows},[deterministic,{minor_version,2}]),
    Path = filename:join(Output,"sublist.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,Cases),
    Report = #{total => length(Rows),exceptions => length(Rows)-maps:get(value,Groups),groups => Groups,
               beamSha256 => Digest,captureSha256 => binary:encode_hex(crypto:hash(sha256,Cases))},
    ok = file:write_file(filename:join(Output,"oracle.json"),[json:encode(Report),$\n]),
    io:format("~p~n",[Report]).

observe(Args) ->
    try apply(lists,sublist,Args) of
        Result -> {value,Result}
    catch Class:Reason:Stack ->
        Frames = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
        true = Frames =/= [],
        true = lists:all(fun({M,_,_,_}) -> M =:= lists end,Frames),
        {exception,Class,Reason,Frames}
    end.

category({value,_}) -> value;
category({exception,error,function_clause,[{lists,sublist,[_,_],_}|_]}) -> guard;
category({exception,error,function_clause,[{lists,sublist,[_,_,_],_}|_]}) -> start;
category({exception,error,function_clause,[{lists,sublist_2,[_,_],_}|_]}) -> helper.
