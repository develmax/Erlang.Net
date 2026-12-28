%% Oracle-only callback supplied by the compatibility test.
-module(xml_export_fixture).
-export(['#xml-inheritance#'/0,forward/4,rewrite/4,carry/4,chain/4,resolve/3]).

'#xml-inheritance#'() -> [xmerl_xml].

forward(_,_,_,_) -> {'#xml-alias#',carry}.
rewrite(_,_,_,_) -> {'#xml-redefine#',[{leaf,["changed"]}]}.
chain(_,_,_,_) -> {'#xml-alias#',rewrite}.
carry(Data,Attrs,State,Element) -> {seen,Data,Attrs,State,Element}.

resolve(entity,known,_) -> {known,external,{local,{ndata,raw}}};
resolve(entity,_,_) -> undefined.
