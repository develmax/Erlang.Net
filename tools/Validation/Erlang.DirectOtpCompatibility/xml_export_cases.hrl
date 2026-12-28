%% Exercise XML callbacks by name and by explicit search order. The oracle
%% leaves each nested iolist and every exception frame intact.
xml_exports(M) ->
    Renderers = [xmerl_xml,xmerl_html,xmerl_otpsgml,xmerl_sgml,xmerl_text,xmerl_xml_indent],
    Chains = [[N] || N <- Renderers] ++ [[xmerl_sgml,xmerl_html],[xmerl_xml_indent,xmerl_xml],
                                         [xmerl_text,xmerl_html],[missing_xml_callback,xmerl_xml]],
    Handlers = Renderers ++ Chains ++ [[],[missing_xml_callback]],
    Attributes = [{id,7},{title,"<&>'"}],
    Simple = {outer,Attributes,[{p,["x"]},br,"A & B"]},
    Element = xmerl_lib:expand_element(Simple),
    Text = #xmlText{value=["hello",<<" world">>],pos=1},
    Data = #xmlText{value="raw]]>text",type=cdata,pos=2},
    Comment = #xmlComment{value="a--b",pos=3},
    Instruction = #xmlPI{name=target,value="text",pos=4},
    Declaration = #xmlDecl{vsn="1.0",encoding="UTF-8",standalone=yes,attributes=[]},
    Elements = [Element,#xmlElement{name=br,pos=1},#xmlElement{name=p,pos=2,parents=[{outer,1}]},
                Text,Data,Comment,Instruction,Declaration],
    SimpleElements = [Simple,br,{p,["p"]},{node,[],[]},Text,Data,Comment,Instruction,Declaration],
    Roots = [[],[{prolog,"<custom>"}],[{version,"1.0"},{header,"custom"}]],
    Export = [{export,[Items,N]} || N <- Handlers,Items <- [[],[Element],Elements,[Text],[Comment]]] ++
             [{export,[Items,N,A]} || N <- Handlers,Items <- [[],[Element],[Data]],A <- Roots] ++
             [{export_content,[Items,N]} || N <- Chains ++ [[]],Items <- [[],Elements,[Comment],[Text,Element,Data]]] ++
             [{export_element,[E,N]} || N <- Handlers,E <- Elements] ++
             [{export_element,[E,N,State]} || E <- Elements,N <- Handlers,State <- [state0,[{a,1}]]],
    Compact = [{export_simple,[Items,N]} || N <- Handlers,Items <- [[],[Simple],[br,p],SimpleElements]] ++
              [{export_simple,[Items,N,A]} || N <- Handlers,Items <- [[Simple],[{"text"}]],A <- Roots] ++
              [{export_simple_content,[Items,N]} || N <- Handlers,Items <- [[],[Simple],SimpleElements]] ++
              [{export_simple_element,[E,N]} || N <- Handlers,E <- SimpleElements],
    Callbacks = [{callbacks,[N]} || N <- Renderers ++ [missing_xml_callback,[],{},7,<<"xml">>]],
    Bad = [{F,[X,N]} || F <- [export,export_simple,export_content,export_element,
                            export_simple_content,export_simple_element],
                       X <- [bad,42,{},[bad],[Element|tail],{wrong}],N <- [xmerl_xml,[],7]] ++
          [{F,[[Element],xmerl_xml,A]} || F <- [export,export_simple],A <- [bad,{},[bad],[{k,#{}}]]] ++
          [{export_element,[#xmlElement{name=Name,pos=1},N]} || Name <- [42,{},"string",<<"tag">>],
                                                              N <- [xmerl_xml,[xmerl_text]]] ++
          [{export_element,[Text,N]} || N <- [[xmerl_lib],[42],[missing_xml_callback|bad]]] ++
          [{export_element,[#xmlText{value=bad,type=unknown},xmerl_text,state]},
           {export_element,[#xmlElement{name=sample,content=[bad]},xmerl_xml]},
           {export_content,[[#xmlElement{name=sample,content=bad}], [xmerl_xml]]},
           {export_content,[[Text,Text,Text,bad],[xmerl_text]]},
           {export_simple,[[{p,[bad],[{}]}],xmerl_html]},
           {export,[[Element],missing_xml_callback]},
           {export_element,[#xmlElement{name='#root#',parents=[{a,1}]},xmerl_xml]}],
    Tags = [forward,rewrite,chain,carry],
    Providers = [xml_export_fixture,[xml_export_fixture,xmerl_xml],[xmerl_text,xml_export_fixture]],
    Custom = [{callbacks,[N]} || N <- [xml_export_fixture,xml_export_cycle]] ++
             [{export_simple_element,[{Tag,Attributes,["X"]},N]} || Tag <- Tags,N <- Providers] ++
             [{export_element,[Element#xmlElement{name=Tag},N,Acc]} ||
                        Tag <- Tags,N <- Providers,Acc <- [state0,[],[1,2,3]]] ++
             [{export_simple,[[{outer,[{Tag,[]}]}],xml_export_fixture]} || Tag <- Tags] ++
             [{export_simple_content,[[{Tag,[]},{Tag,[{child,[]}]}],xml_export_fixture]} || Tag <- Tags] ++
             [{export_simple,[[],xml_export_cycle]}],
    xml_direct_cases(M,Export ++ Compact ++ Callbacks ++ Bad ++ Custom).
