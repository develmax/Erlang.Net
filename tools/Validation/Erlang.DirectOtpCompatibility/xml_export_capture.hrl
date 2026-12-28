%% The XML callback modules share this capture with the exporter and the
%% DTD validator. Use the release records, including scanner defaults.
-include("../../../src/Otp/Original/Data/Erlang.Otp.Xmerl.Beam/Otp/include/xmerl.hrl").

xml_export_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"DataModules">> := Data,<<"Modules">> := Standalone} = json:decode(Plan),
    Get = fun(M,Rows) ->
        [Row] = [R || #{<<"Input">> := #{<<"Module">> := Name}} = R <- Rows,
                      Name =:= atom_to_binary(M)],
        Row
    end,
    [xml_export_fixture(Root,N) || N <- [xml_export_fixture,xml_export_cycle]],
    Names = [xmerl,xmerl_validate,xmerl_html,xmerl_otpsgml,xmerl_sgml,xmerl_xml,xmerl_xml_indent,
             xmerl_lib,xmerl_ucs],
    [begin {module,M} = code:ensure_loaded(M) end || M <- [xmerl_text|Names]],
    Profiles = [library_process(Root,Get(N,Data),fun xml_export_cases/1) || N <- Names],
    #{<<"Input">> := Input} = Get(xmerl_text,Standalone),
    {xmerl_text,File,Sha,Api,Imports,_} = pin(Root,Input),
    Leaf = {{xmerl_text,File,Sha,Api,Imports,[]},[],xml_export_cases(xmerl_text)},
    Captures = Profiles ++ [Leaf],
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Kinds = lists:foldl(fun({K,_,_,_,_},A) -> maps:update_with(K,fun(N) -> N+1 end,1,A) end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    Path = filename:join(Output,"xml-export.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[deterministic,{minor_version,2}])),
    io:format("~p XML calls, ~p exceptions, ~p~n",[length(Cases),Errors,Kinds]).

%% The two synthetic providers are independent of every OTP image. They
%% are compiled into memory only in this explicit validation process.
xml_export_fixture(Root,Name) ->
    Relative = "tools/Validation/Erlang.DirectOtpCompatibility/" ++ atom_to_list(Name) ++ ".erl",
    Source = filename:join(Root,Relative),
    {ok,Name,Binary,[]} = compile:file(Source,[binary,return_errors,return_warnings,deterministic]),
    {module,Name} = code:load_binary(Name,Relative,Binary).

xml_export_cases(xmerl = M) -> xml_exports(M);
xml_export_cases(xmerl_validate = M) -> xml_validation(M);
xml_export_cases(xmerl_lib = M) ->
    Xml = xmerl_lib:expand_element(sample),
    Simple = [{F,["XML"]} || F <- [export_text,flatten_text,export_comment,export_cdata,
                                 export_attribute,to_lower,is_name,is_ncname]] ++
             [{F,[sample]} || F <- [start_tag,end_tag,empty_tag,expand_element,normalize_element]] ++
             [{F,[sample,[]]} || F <- [start_tag,empty_tag,markup]] ++
             [{F,[sample,1,[]]} || F <- [expand_element,normalize_element]] ++
             [{F,[[]]} || F <- [expand_content,normalize_content,expand_attributes,
                                  is_empty_data,remove_whitespace,simplify_content]] ++
             [{F,[[],1,[]]} || F <- [expand_content,normalize_content,expand_attributes]] ++
             [{F,[65]} || F <- [is_char,is_letter,is_namechar]] ++
             [{markup,[sample,[],[]]},{find_attribute,[key,[]]},{simplify_element,[Xml]},
              {is_facet,[minLength]},{is_builtin_simple_type,["string"]},{is_xsd_string,["string"]},
              {detect_charset,[[60,63]]},{detect_charset,[undefined,[60,63]]}],
    Transform = [begin
        {value,_} = Result = call(M,F,[erlang:make_fun(erlang,Op,Arity)|Tail]),
        {xml_transform,M,F,[{erlang,Op,Arity}|Tail],Result}
    end || {F,Op,Arity,Tail} <- [{mapxml,abs,1,[[-1]]},{foldxml,max,2,[0,[2,4]]},
                                 {mapfoldxml,append_element,2,[a,[{sample}]]}]],
    library_calls(M,Simple) ++ Transform;
xml_export_cases(xmerl_ucs = M) ->
    Fixed = [from_ucs2be,from_ucs2le,from_ucs4be,from_ucs4le,from_utf16be,from_utf16le],
    Other = [to_ucs2be,to_ucs2le,to_ucs4be,to_ucs4le,to_utf16be,to_utf16le,to_utf8,is_ascii,
             is_bmpchar,is_iso10646,is_iso646_basic,is_latin1,is_unicode,is_visible_ascii,is_visible_latin1],
    Inputs = [{F,[65]} || F <- Other] ++ [{F,[[]]} || F <- [from_latin9,from_utf8|Fixed]] ++
             [{F,[[],[]]} || F <- Fixed] ++ [{to_unicode,["XML",'utf-8']},{is_incharset,[65,'iso_646.basic:1983']}],
    library_calls(M,Inputs);
xml_export_cases(M) ->
    Methods = [F || F <- ['#text#','#cdata#','#comment#'],erlang:function_exported(M,F,1)],
    Element = #xmlElement{name=sample,pos=1},
    Inputs = [{'#xml-inheritance#',[]}] ++ [{F,["sample"]} || F <- Methods] ++
             [{'#root#',[[],[],[],Element]},{'#element#',[sample,[],[],[],Element]}] ++
             [{p,[[],[],[],Element]} || erlang:function_exported(M,p,4)],
    library_calls(M,Inputs).
