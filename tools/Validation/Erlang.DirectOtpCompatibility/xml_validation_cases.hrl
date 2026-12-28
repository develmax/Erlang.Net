%% Route lookup through a named table in the process that owns each case.
%% The table name is stable in ETF. The contents change between validations.
xml_validation(M) ->
    Table = ets:new(xml_dtd_rules,[set,named_table]),
    Scanner = #xmerl_scanner{rules=Table,doctype_name=doc},
    39 = tuple_size(Scanner),
    11 = #xmerl_scanner.rules,
    27 = #xmerl_scanner.rules_read_fun,
    Doc = #xmlElement{name=doc,pos=1},
    A = #xmlElement{name=a,pos=1},
    B = #xmlElement{name=b,pos=2},
    Comment = #xmlComment{value="ok",pos=2},
    PI = #xmlPI{name=pi,value="ok",pos=3},
    Text = #xmlText{value="body",pos=4},
    Space = #xmlText{value=" \r\n\t",pos=5},
    Unknown = #xmlElement{name=unknown,pos=1},
    Rules = [empty,any,a,b,'#PCDATA',{'*',a},{'+',a},{'?',a},{choice,[a,b]},
             {seq,[a,b]},{seq,[{'?',a},b]},{seq,[a,{'*',b}]},{seq,[{'*',a},{'+',b}]},
             {choice,[{seq,[b,a]},a]},{'*',{choice,[a,b]}}],
    Contents = [[],[A],[B],[Unknown],[A,B],[B,A],[A,A,B,B],[B,B],[Text],[Space],
                [Space,A,Space],[Comment,A],[A,Comment],[PI,B],[Comment],[PI],[A,Text],
                [Comment,Text,Comment],[Text,Text],[A,B,Unknown],[A,Space,B],[Space,A,Space,B,Space]],
    Base = [{{elem_def,a},A#xmlElement{content=empty}},{{elem_def,b},B#xmlElement{content=empty}}],
    ContentCases = [{Scanner#xmerl_scanner{standalone=SA},Doc#xmlElement{content=Children},
                     [{{elem_def,doc},Doc#xmlElement{content=Rule,elementdef=Env}}|Base]}
        || Rule <- Rules, Children <- Contents, {SA,Env} <- [{no,prolog},{yes,{external,dtd}}]],
    Attribute = #xmlAttribute{name=id,pos=1,normalized=true},
    Types = ['CDATA','NMTOKEN','NMTOKENS','ID','IDREF','IDREFS',
             {enumeration,[a,b]},{enumeration,[a,a]},{notation,[a,b]},untyped],
    Values = ["a","b","with space","!","", "a-b", " name "],
    Defaults = [{no_value,'#REQUIRED'},{no_value,'#IMPLIED'},{"a",'#FIXED'},{"b",default}],
    Attributes = [[],[#xmlAttribute{name=other,value="a"}]] ++
                 [[Attribute#xmlAttribute{value=V}] || V <- Values],
    AttrCases = [{Scanner#xmerl_scanner{standalone=SA},Doc#xmlElement{attributes=Supplied},
                  [{{elem_def,doc},Doc#xmlElement{attributes=[{id,Type,IF,Decl,Env}],content=empty}}]}
        || Type <- Types,{IF,Decl} <- Defaults,Supplied <- Attributes,{SA,Env} <- [{no,internal},{yes,{external,dtd}}]],
    RootCases = [{Scanner,Doc,[]},{Scanner,Unknown,[]},{Scanner#xmerl_scanner{doctype_DTD=option_provided},A,Base},
                 {Scanner,Doc#xmlElement{content=[Unknown]},[{{elem_def,doc},Doc#xmlElement{content=any}}]},
                 {Scanner,Doc#xmlElement{content=[A]},[{{elem_def,doc},Doc#xmlElement{content=a}}]},
                 {Scanner,Doc,[{{elem_def,doc},Doc#xmlElement{content=empty,
                    attributes=[{a,'ID',no_value,'#IMPLIED',internal},{b,'ID',no_value,'#IMPLIED',internal}]}}]},
                 {Scanner,Doc#xmlElement{content=[Space],attributes=[Attribute#xmlAttribute{value="x"}]},
                          [{{elem_def,doc},Doc#xmlElement{content=any}}]},
                 {Scanner,Doc,[{{elem_def,doc},wrong_record}]},
                 {Scanner,Doc#xmlElement{content=[invalid]},[{{elem_def,doc},Doc#xmlElement{content=a}}]},
                 {Scanner,Doc#xmlElement{attributes=[invalid]},[{{elem_def,doc},Doc#xmlElement{content=empty}}]}] ++
                [{invalid,Other,[]} || Other <- [Doc,bad,[],{},#{}]],
    Cases = [xml_validate(M,Table,S,E,Entries) ||
        {S,E,Entries} <- lists:uniq(RootCases ++ ContentCases ++ AttrCases)],
    Entities = [xml_entity_case(M,Table,Scanner,Doc,Attribute,Type,Value) ||
        Type <- ['ENTITY','ENTITIES'], Value <- ["known","absent","known known","known absent","absent known",""]],
    true = ets:delete(Table),
    Cases ++ Entities.

xml_entity_case(M,Table,Scanner,Doc,Attribute,Type,Value) ->
    Rule = {id,Type,no_value,'#REQUIRED',internal},
    Entry = {{elem_def,doc},Doc#xmlElement{attributes=[Rule],content=empty}},
    S = Scanner#xmerl_scanner{rules_read_fun=fun xml_export_fixture:resolve/3},
    E = Doc#xmlElement{attributes=[Attribute#xmlAttribute{value=Value}]},
    {xml_rules,Data,validate,[S,E],{value,_} = Result} = xml_validate(M,Table,S,E,[Entry]),
    %% The named reader is reconstructed in the selected test runtime.
    {xml_entity,Data,validate,[Scanner,E],Result}.

xml_validate(M,Table,S,E,Entries) ->
    true = ets:delete_all_objects(Table),
    true = ets:insert(Table,Entries),
    Request = [S,E],
    Result = case call(M,validate,Request) of
        {value,{'EXIT',{Reason,Stack}}} when is_list(Stack), Stack =/= [] ->
            %% validate/2 returns caught errors as data, including the host
            %% caller. Use the same guest boundary as for an uncaught error.
            Guest = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
            true = Guest =/= [],
            {value,{'EXIT',{Reason,Guest}}};
        Answer -> Answer
    end,
    {xml_rules,{M,Entries},validate,Request,Result}.
