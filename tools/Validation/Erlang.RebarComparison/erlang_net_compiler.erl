-module(erlang_net_compiler).
-export([context/1, needed_files/4, dependencies/3, dependencies/4,
         compile/4, compile_and_track/4, clean/2, format_error/1]).

context(A) -> rebar_compiler_erl:context(A).
needed_files(A,B,C,D) -> rebar_compiler_erl:needed_files(A,B,C,D).
dependencies(A,B,C) -> rebar_compiler_erl:dependencies(A,B,C).
dependencies(A,B,C,D) -> rebar_compiler_erl:dependencies(A,B,C,D).
clean(A,B) -> rebar_compiler_erl:clean(A,B).
format_error(A) -> rebar_compiler_erl:format_error(A).

compile(Source, Targets, Config, Opts) ->
    {ok, _} = compile_and_track(Source, Targets, Config, Opts),
    ok.

compile_and_track(Source, [{Ext, Out}], _, Opts) ->
    rebar_compiler_epp:flush(),
    Target = filename:join(Out, filename:basename(Source, ".erl") ++ Ext),
    {ok,Vsn} = application:get_key(compiler, vsn),
    Build = [{outdir,Out},no_spawn_compiler_process|Opts] ++ compile:env_compiler_options(),
    {ok,Cwd} = file:get_cwd(),
    Request = #{source => str(Source), target => str(Target), cwd => str(Cwd),
                version => str(Vsn), options => [option(O) || O <- Build],
                paths => [str(filename:absname(P)) || P <- code:get_path()]},
    Name = binary:encode_hex(crypto:hash(sha256, str(Target))),
    Path = filename:join(os:getenv("ERLANG_NET_TRACE"), binary_to_list(Name) ++ ".json"),
    ok = file:write_file(Path, json:encode(Request)),
    Port = open_port({spawn_executable,os:getenv("ERLANG_NET_DOTNET")},
                     [{args,[os:getenv("ERLANG_NET_DRIVER"),Path]},exit_status,stderr_to_stdout,binary]),
    wait(Port, Source),
    true = filelib:is_regular(Target),
    io:format("Erlang.Net compiled ~ts~n",[Source]),
    {ok,[{Source,Target,[{compiler_version,Vsn}|Build]}]}.

str(S) -> unicode:characters_to_binary(S).

option({i,Path}) -> [i,str(Path)];
option({outdir,Path}) -> [outdir,str(Path)];
option({d,Name}) -> [d,Name];
option({d,Name,Value}) -> [d,Name,base64:encode(term_to_binary(Value))];
option(A) when is_atom(A) -> [A].

wait(Port, Source) ->
    receive
        {Port,{data,Bytes}} -> io:put_chars(Bytes), wait(Port,Source);
        {Port,{exit_status,0}} -> ok;
        {Port,{exit_status,Status}} -> error({compiler_failed,Source,Status})
    end.
