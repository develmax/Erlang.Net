%% Keep the first occurrence of each direct input when boundary tables
%% overlap examples in the same fixture. Do not sort callback arguments.
xml_direct_cases(M,Pairs) ->
    library_calls(M,lists:uniq(Pairs)).

%% Local XML terms, character classes and recursive callbacks.
xml_library_cases(M) ->
    Text = ["text","&<>\"'","--","]]>",[65,[66],<<"<">>],<<"&a">>,[<<"&">>|<<">">>],
            [],[16#10FFFF],[$a|bad],[bad],<<7:5>>,a,123,{},#{}],
    Formatters = [export_text,flatten_text,export_comment,export_cdata,export_attribute,to_lower],
    TextPairs = [{F,[T]} || F <- Formatters,T <- Text],
    Tags = [name,'q:n',"tag",[],17,{ns,name},<<"tag">>],
    Attrs = [{label,"a < b\""}, {n,42}, {kind,blue}],
    Expanded = xmerl_lib:expand_attributes(Attrs),
    AttrForms = [[],Attrs,[{label,<<"foo">>}],Expanded,[{label,[<<"nested">>,38]}],
                 [{bad,#{}}],[{1,2}],[{bad}],bad,#{},[bad],[{k,1}|bad]],
    TagPairs = [{F,[Name]} || F <- [start_tag,end_tag,empty_tag],Name <- Tags] ++
               [{F,[Name,A]} || F <- [start_tag,empty_tag],Name <- Tags,A <- AttrForms] ++
               [{markup,[Name,D]} || Name <- Tags,D <- Text] ++
               [{markup,[Name,A,D]} || Name <- [name,"tag"],A <- AttrForms,D <- [[],["abc"]]] ++
               [{find_attribute,[K,As]} || K <- [label,kind,unknown,42],As <- [[],Expanded,Attrs,[bad],bad,[bad|bad]]],
    Parent = [{root,1}],
    XmlDecl = {xmlDecl,"1.0","UTF-8",yes,Attrs},
    XmlText = {xmlText,[],2,[],["a",<<"b">>],text},
    XmlPI = {xmlPI,pi,[],3,"a"},
    XmlComment = {xmlComment,[],4,[],<<"ok">>},
    Content = [XmlDecl,XmlText,XmlPI,XmlComment],
    Nested = {outer,Attrs,[{inner,["x"]}," ",["a",<<"b">>],{leaf,[],[]}]},
    Element = xmerl_lib:expand_element(Nested),
    Elements = [name,{tag,[]},{tag,Attrs,[]},Nested,Element,setelement(3,Element,{ns,name}),
                [],"text",["a",<<"b">>],42,{},#{},<<"not_text">>,{bad},{1,[],[]}|Content],
    Contents = [[],Content,[Nested],[{[one,two]}],Elements,[Element],[" "],[XmlText],
                [name,[],XmlText],[{bad}],[name|bad],bad,#{},<<"text">>],
    AttrPairs = [{expand_attributes,[A]} || A <- AttrForms] ++
                [{expand_attributes,[A,3,Parent]} || A <- AttrForms],
    ElementPairs = [{F,[E]} || F <- [expand_element,normalize_element,simplify_element],E <- Elements] ++
                   [{F,[E,P,Parent]} || F <- [expand_element,normalize_element],E <- Elements,P <- [3,bad]],
    ContentPairs = [{F,[C]} || F <- [expand_content,normalize_content,simplify_content,
                                    is_empty_data,remove_whitespace],C <- Contents] ++
                   [{F,[C,P,Parent]} || F <- [expand_content,normalize_content],
                                          C <- Contents,P <- [3,bad]],
    CodePoints = lists:seq(-1,256) ++
        [16#300,16#3D5,16#4E00,16#9FA5,16#9FA6,16#B7,16#2D0,16#D7FF,16#D800,
         16#DC00,16#E000,16#FFFD,16#FFFE,16#FFFF,16#10000,16#10FFFF,16#110000,
         1 bsl 82,bad,1.5,65.0,{},#{},<<1>>,[]],
    Borders = xml_class_edges(M),
    CharPairs = [{F,[N]} || F <- [is_letter,is_namechar,is_char],N <- CodePoints] ++
                [{F,[N]} || F <- [is_letter,is_namechar],N <- Borders],
    Names = ["a","a.b","-a","a:b","_","_q:abc",":x",[16#4E00,$a],[$a,16#300],"1","a!","",
             [$a|bad],[bad],123,{},<<1>>,alpha,'x:a',''],
    NamePairs = [{F,[N]} || F <- [is_name,is_ncname],N <- Names],
    Facets = [length,minLength,maxLength,pattern,enumeration,whiteSpace,maxInclusive,
              maxExclusive,minInclusive,minExclusive,totalDigits,fractionDigits,missing,"minLength"],
    Types = ["string","normalizedString","token","integer","boolean","int","date","QName",
             "base64Binary","NMTOKENS","positiveInteger","Name","NCName","ID","NOTATION",
             "duration","unsignedByte","none",[],string,missing,<<"string">>,{}],
    Schema = 'http://www.w3.org/2001/XMLSchema',
    TypePairs = [{is_facet,[F]} || F <- Facets] ++
                [{F,[T]} || F <- [is_builtin_simple_type,is_xsd_string],T <-
                    Types ++ [{Name,[],Space} || Name <- Types,Space <- [Schema,other]]],
    Bytes = [[],[0,0,254,255,0,0,0,65],[255,254,0,0,65,0,0,0],[254,255,0,65],
             [255,254,65,0],[239,187,191,65],[239,187,191,194,128],[239,187,191,255],
             [0,0,0,60],[60,0,0,0],[0,60,0,63],[60,0,63,0],[254,255,0],
             [254,255,216,0],[255,254,65],[1,2],<<"text">>,bad,{}],
    Charsets = [undefined,'utf-8','utf-16be','utf-16le','iso-10646-utf-1',"utf-8",latin1],
    CharsetPairs = [{detect_charset,[B]} || B <- Bytes] ++
                   [{detect_charset,[C,B]} || C <- Charsets,B <- Bytes],
    MapPairs = [{mapxml,[fun erlang:abs/1,X]} || X <- [[],[-1,2,-3],-5,[[-2,3],4]]] ++
               [{foldxml,[fun erlang:max/2,0,X]} || X <- [[],[1,-1,8,2],-2,Element,[Element]]] ++
               [{mapfoldxml,[fun erlang:append_element/2,a,X]} ||
                    X <- [[],[{x},{y}],{z},[[{a},{b}],{z}]]],
    Pairs = TextPairs ++ TagPairs ++ AttrPairs ++ ElementPairs ++ ContentPairs ++ CharPairs
        ++ NamePairs ++ TypePairs ++ CharsetPairs,
    %% Keep callback descriptors separate from the actual calls. No
    %% executable external fun has to be reconstructed from the trace.
    Callbacks = [begin
        {module,erlang} = erlang:fun_info(Callback,module),
        {name,Name} = erlang:fun_info(Callback,name),
        {arity,Arity} = erlang:fun_info(Callback,arity),
        {value,_} = Result = call(M,F,[Callback|Rest]),
        {xml_transform,M,F,[{erlang,Name,Arity}|Rest],Result}
    end || {F,[Callback|Rest]} <- MapPairs],
    Events = [{expand_attributes, [[done], [{{id,42},[done]}],
                                   [{{id,2},[{{label,<<"x">>},[done]}]}]]},
              {expand_content, [[done],[{name,[done]}],[{"one",[{c,[done]}]}]]},
              {normalize_content, [[done],[{name,[done]}],[{[<<"x">>],[{c,[done]}]}]]}],
    Streams = [begin
        {value,_} = Result = call(M,F,[[{fun erlang:hd/1,State}]|Rest]),
        {xml_stream,M,F,[{erlang,hd,State}|Rest],Result}
    end || {F,States} <- Events, State <- States, Rest <- [[],[3,Parent]]],
    BadCallbacks = [{mapxml,[bad,X]} || X <- [name,Element,[name],[Element]]] ++
                   [{F,[bad,a,X]} || F <- [foldxml,mapfoldxml],X <- [name,Element,[name],[Element]]],
    xml_direct_cases(M,Pairs ++ BadCallbacks) ++ Callbacks ++ Streams.

%% Extract every integer threshold in the release character classes.
%% Exercise each boundary and both neighbours through the public API.
xml_class_edges(M) ->
    {M,Image,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,Forms}}]}} = beam_lib:chunks(Image,[abstract_code]),
    Helpers = [is_char,is_letter,is_namechar,is_base_char,is_ideographic,
               is_combining_char,is_digit,is_extender],
    Numbers = lists:usort(lists:append(
        [xml_class_constants(Form) || {function,_,F,1,_} = Form <- Forms,lists:member(F,Helpers)])),
    lists:usort([N + K || N <- Numbers,K <- [-1,0,1],N + K > 256]).

xml_class_constants({integer,_,N}) when is_integer(N),N >= 256 ->
    [N];
xml_class_constants(Tuple) when is_tuple(Tuple) ->
    xml_class_constants(tuple_to_list(Tuple));
xml_class_constants([X|Rest]) ->
    xml_class_constants(X) ++ xml_class_constants(Rest);
xml_class_constants(_) ->
    [].
