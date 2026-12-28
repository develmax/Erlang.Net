%% Keep the original profiles intact and capture two transport encodings
%% of exactly the same OTP terms. No ordering information is supplied to
%% the receiving runtime except the byte stream it is asked to decode.
map_transport_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    Capture = fun(Atom) ->
        Name = atom_to_binary(Atom),
        [Row] = [R || #{<<"Input">> := #{<<"Module">> := M}} = R <- All, M =:= Name],
        case Atom of
            %% Use the same graph inputs without checking an expected
            %% atom-table order before constructing the graphs.
            graph -> library_process(Root,Row,fun graph_inputs/1);
            _ -> library_process(Root,Row)
        end
    end,
    ok = map_transport_write(Output,"compiler",[Capture(M) || M <- [graph,prettypr]]),
    ok = map_transport_write(Output,"types",[Capture(beam_types)]).

map_transport_write(Output,Name,[{Pin,Deps,[First,Second|Rest]}|More]=Terms) ->
    true = First =/= Second,
    Canonical = term_to_binary(Terms,[deterministic,{minor_version,2}]),
    Wire = term_to_binary(Terms,[{minor_version,2}]),
    Terms = binary_to_term(Wire),
    Terms = binary_to_term(Canonical),
    Canonical = term_to_binary(binary_to_term(Wire),[deterministic,{minor_version,2}]),
    %% Same API and number of calls, different order. This must be refused
    %% before executing even the first input.
    Different = [{Pin,Deps,[Second,First|Rest]}|More],
    true = Terms =/= Different,
    Bad = term_to_binary(Different,[{minor_version,2}]),
    lists:foreach(fun({Suffix,Bytes}) ->
        File = filename:join(Output,Name ++ Suffix),
        ok = filelib:ensure_dir(File),
        ok = file:write_file(File,Bytes)
    end,[{".etf",Canonical},{"-wire.etf",Wire},{"-changed.etf",Bad}]).
