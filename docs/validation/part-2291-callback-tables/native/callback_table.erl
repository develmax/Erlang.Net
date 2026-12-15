-module(callback_table).
-export([make/1,run/2]).
-record(data,{key,value}).
make(R) ->
    (if R#data.key =:= [] -> []; true -> [{name, atom_to_list(R#data.key)}] end
     ++ [{one,fun early/1},{item,R#data.value},{two,fun late/1},{three,fun final/1}]).
early(X) -> {a,X}.
late(X) -> {b,X}.
final(X) -> {c,X}.
run(N,X) ->
    case catch convert(N,X) of
        {invalid,At,Why} -> {At,Why};
        Other -> Other
    end.
convert(N,zero) -> reject(N,empty);
convert(N,one) -> reject(N,missing);
convert(N,{bad,V}) -> reject(N,{reason,V});
convert(N,other) -> reject(N,{"other",[N]}).
reject(N,empty) -> reject(N,{"empty",[]});
reject(N,missing) -> reject(N,{"missing",[]});
reject(N,{reason,S}) -> reject(N,{"invalid",[lists:reverse(S)]});
reject(N,D) -> throw({invalid,N,D}).
