-module(state_products).
-export([start/2,choose/2,raw/2]).
-record(bucket,{data=#{},seen=sets:new(),path=empty}).
start(Keys,D) -> S=#bucket{data=D}, {S,dispatch(Keys,S)}.
dispatch(Keys,#bucket{data=D}=State) ->
    {D1,Items}=reduce(Keys,D,[]),
    {State#bucket{data=D1},Items}.
reduce([K|T],D,A) -> reduce(T,D,[K|A]);
reduce([],D,A) -> {D,A}.
choose(Set,#bucket{seen=S}=B) ->
    case sets:is_disjoint(Set,S) of
        true -> B#bucket{path={previous,B#bucket.path}};
        false -> create({resume,B})
    end.
create(Label) -> #bucket{path=Label}.
raw(Set,#bucket{seen=S}=B) ->
    case sets:is_disjoint(Set,S) of
        true -> B#bucket{path={previous,B#bucket.path}};
        false -> #bucket{path={resume,B}}
    end.
