#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

main([]) ->
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    Calls=[{M,F,Mode,Type,Extended} || {M,F}<-[{io_lib,format},{io_lib,fwrite},{io_lib,build_text},{io_lib_format,fwrite},{io_lib_format,build}],
                               Mode<-["~Kp","~Kw"],
                               Type<-[ok,repeated,hidden,throw,exit,error,undef,system_limit,alternate,late_failure,nested],
                               Extended<-[false,true]],
    Results=[{Call,run(Call)}||Call<-Calls],
    io:format("~p comparison rows~n",[length(Results)]),
    Responses=[Result||{_,Result}<-Results],
    ok=file:write_file("io_text_compare.etf",term_to_binary(Responses,[{minor_version,2}]),[exclusive]).

run({M,F,Mode,Type,Extended}) ->
    put(visited,[]),
    Compare=fun(K,V) ->
        put(visited,[{K,V}|get(visited)]),
        Visit=length(get(visited)),
        case Type of
            throw -> throw(compare);
            exit -> exit(compare);
            error -> erlang:error(compare);
            undef -> erlang:error(undef);
            system_limit -> erlang:error(system_limit);
            alternate when Visit rem 2 =:= 0 -> K=<V;
            late_failure when Visit =:= 2 -> throw(compare);
            nested ->
                try io_lib_format:fwrite("~Kw",[fun(_,_) -> error(undef) end,#{1=>a,2=>b}]) of
                    _ -> throw(unexpected)
                catch error:undef -> K>=V end;
            _ -> K>=V
        end
    end,
    Map=#{1=>a,2=>b},
    Value=case Type of
        repeated -> {Map,Map};
        alternate -> {Map,Map};
        late_failure -> {Map,Map};
        hidden -> [];
        _ -> Map
    end,
    Args=[Compare,Value],
    Short=case F of
        build_text->[io_lib:scan_format(Mode,Args)];
        build->[io_lib:scan_format(Mode,Args)];
        _->[Mode,Args]
    end,
    Input=case Extended of true -> Short++[[]]; false -> Short end,
    Result=try apply(M,F,Input) of Output->{ok,Output}
           catch C:R:S when M==io_lib ->
                  [{Module,Fn,Arguments,Info}|_]=S,
                  {C,R,Module,Fn,length(Arguments),proplists:get_value(line,Info)};
                 C:R->{C,R}
           end,
    {Result,lists:reverse(erase(visited))}.
