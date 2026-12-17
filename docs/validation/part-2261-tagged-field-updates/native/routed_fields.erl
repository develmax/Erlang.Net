-module(routed_fields).
-export([set/2,clear/2,other/2]).
-record(config,{tags=[],groups=[],ids=[]}).
set({tag,V},S) -> S#config{tags=lists:delete(V,S#config.tags)};
set({group,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
set({id,V},S) -> S#config{ids=lists:delete(V,S#config.ids)}.
clear({g,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
clear({t,V},S) -> S#config{tags=lists:delete(V,S#config.tags)}.
other({g,V},S) -> S#config{groups=lists:delete(V,S#config.groups)};
other(_,S) -> S.
