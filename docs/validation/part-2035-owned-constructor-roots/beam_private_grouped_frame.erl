-module(beam_private_grouped_frame).
-export([run/1]).
run(Flags) -> fold(Flags,lists:keymember(detached,1,Flags),undefined).
fold([{alpha,[Name]}|Tail], Attached, _) -> fold(Tail,Attached,{list_to_atom(Name),start,[]});
fold([{beta,[]}|Tail], false, _) -> fold(Tail,false,eof);
fold([_|Tail],Attached,Value) -> fold(Tail,Attached,Value);
fold([],_,Value)->Value.
