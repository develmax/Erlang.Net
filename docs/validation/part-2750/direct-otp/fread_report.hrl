%% The OTP suite drives fread through the file server. The captured calls
%% are replayed directly against each owner with their exact continuations.
fread_summary(Run,Reader) ->
    Bytes = file(Run,"fread.etf"),
    Digest = hash(Bytes),
    <<"F27A4199A71F536883AF80B443515B96CBF7367CEC90405FC5376025411ED9A5">> = Digest,
    #{<<"suite">> := 245, <<"newline">> := 453, <<"controls">> := 1682,
      <<"digest">> := Digest, <<"errors">> := 54, <<"imports">> := 15} =
        json:decode(file(Run,"fread.json")),
    [{io_lib_fread,Path,Stored,Exports,Imports,Tests,[erlang,lists] = Deps}] = binary_to_term(Bytes),
    [{fread,2},{fread,3}] = Exports,
    15 = length(Imports),
    2380 = length(Tests),
    Pin = {io_lib_fread,Path,Stored,Exports,Imports,[]},
    Calls = [{direct,io_lib_fread,F,Args,V} || {F,Args,V} <- Tests],
    Cases = rows(io_lib_fread,Tests),
    {1219,A} = counts(io_lib_fread,fread,2,Cases),
    {1161,B} = counts(io_lib_fread,fread,3,Cases),
    54 = A+B,
    #{privateBodies := 34,beamSha256 := Beam} = Details =
        linked_module(Reader,[{Pin,Deps,Calls}],Cases,library),
    Modes = [fread_mode(Run,Mode,Digest,Beam) || Mode <- ["Managed","Beam","Isolated"]],
    Details#{directCaptureSha256 => Digest, suite => #{cover_fread => 245,io_fread_newlines => 453},
             controls => 1682, modes => Modes}.

fread_mode(Run,Mode,Digest,Beam) ->
    Name = list_to_binary(Mode),
    Managed = Mode =/= "Beam",
    #{<<"backend">> := Name, <<"digest">> := Digest, <<"ManagedOnly">> := Managed,
      <<"observations">> := 2380, <<"results">> := 2380, <<"traces">> := 54,
      <<"equal">> := 2380, <<"mismatches">> := [], <<"owners">> := Owners} =
        json:decode(file(Run,"fread-" ++ Mode ++ ".json")),
    [<<"erlang">>,<<"io_lib_fread">>,<<"lists">>] = lists:sort([maps:get(<<"Module">>,O) || O <- Owners]),
    lists:foreach(fun(#{<<"Module">> := M, <<"backend">> := Backend,
                        <<"InputSha256">> := Image, <<"ManagedAssemblies">> := Assemblies}) ->
        case M =:= <<"io_lib_fread">> andalso not Managed of
            true -> {<<"Beam">>,Beam,[]} = {Backend,Image,Assemblies};
            false -> {<<"Managed">>,null,[_|_]} = {Backend,Image,Assemblies}
        end
    end,Owners),
    #{mode => Name, managedOnly => Managed, calls => 2380, results => 2380, stacks => 54}.
