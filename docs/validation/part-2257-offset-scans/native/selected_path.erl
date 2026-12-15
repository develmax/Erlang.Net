-module(selected_path).
-export([resolve/2,split/1,locate/3,open/2,get_state/1,save/2]).
-record(box,{base,dirs,unused}).
resolve(Input,S) ->
    Parts=?MODULE:split(Input),
    Name=lists:last(Parts),
    Full=case Parts of
        ["!",_|_] -> Input;
        ["prefix",Tail] -> filename:join(S#box.base,Tail);
        _ -> filename:join(S#box.base,Input)
    end,
    Path=?MODULE:locate(S#box.dirs,Name,Full),
    case ?MODULE:open(Path,[read]) of
        {found,Value} ->
            Prev=?MODULE:get_state(S),
            Next=?MODULE:save([{list_to_binary([]),Path,Value}|Prev],S),
            {result,{parts,[]},Next};
        _Missing -> {result,missing,S}
    end.
split("one") -> ["!","x"];
split("two") -> ["prefix","tail"];
split(X) -> [X].
locate(D,N,F) -> {D,N,F}.
open({_, "missing", _},_) -> error;
open(_,_) -> {found,good}.
get_state(_) -> [].
save(X,S) -> {X,S}.
