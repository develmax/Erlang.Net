-module(beam_two_effect_frames).
-export([run/1, alternate/1]).
run(Flags) -> walk(Flags, lists:keymember(detached,1,Flags), undefined).
walk([{alpha,[Name]}|Tail], Flag, _) -> walk(Tail,Flag,{list_to_atom(Name),start,[]});
walk([{beta,[]}|Tail], false, _) -> walk(Tail,false,eof);
walk([{gamma,[Name]}|Tail], Flag, _) -> walk(Tail,Flag,{node,list_to_atom(Name)});
walk([_|Tail],Flag,Value) -> walk(Tail,Flag,Value);
walk([],_,Value) -> Value.
alternate(Flags) -> other(lists:keymember(detached,1,Flags),Flags,undefined).
other(Flag,[{alpha,[Name]}|Tail],_) -> other(Flag,Tail,{list_to_atom(Name),start,[]});
other(false,[{beta,[]}|Tail],_) -> other(false,Tail,eof);
other(Flag,[{gamma,[Name]}|Tail],_) -> other(Flag,Tail,{node,list_to_atom(Name)});
other(Flag,[_|Tail],Value) -> other(Flag,Tail,Value);
other(_,[],Value) -> Value.