%% Preserve the release's nested iolist layout, including empty text.
xml_render_cases(M) ->
    Attrs = [[],xmerl_lib:expand_attributes([{label,"x&y"},{title,42}]),
             xmerl_lib:expand_attributes([{prolog,"header"}]),
             xmerl_lib:expand_attributes([{header,"custom"},{version,"v"},{uri,"local"}])],
    References = [xmerl_lib:expand_attributes([{href,Address}]) ||
                    Address <- ["file.html","file.htm","entry","local#x","part.HTM","file.html#frag"]],
    Text = [[],[[]],<<"t">>,[$<,$&,$>],"--","]]>",["a",64,<<"b">>],[[$<],"x"],
            [<<"a">>,<<"b">>],"\n",bad,16#12345,[a|bad],<<3:5>>,{}],
    Content = [[],[[]],"text",["text"],[[["<a>"],"b",["</a>"]]],["a",[$b]],<<"text">>,bad],
    Tags = [name,area,base,basefont,br,col,frame,hr,img,input,isindex,link,marker,meta,
            param,code,strong,b,underline,dl,dt,dd,ul,li,tt,c,p,unknown,a,"tag"],
    Parents = [[],[{root,1}],[{x,1},{root,2}]],
    Functions = case M of
        xmerl_xml_indent -> ['#text#','#comment#'];
        xmerl_sgml -> ['#text#','#cdata#'];
        xmerl_otpsgml -> ['#text#','#cdata#'];
        _ -> ['#text#','#cdata#','#comment#']
    end,
    Root = [{'#root#',[D,A,P,root]} || D <- [[],["a"]],A <- Attrs,P <- [[],bad]],
    Elements = [{'#element#',[Tag,D,[],[],root]} || Tag <- Tags,D <- [[],["a"]]] ++
        [{'#element#',[name,D,A,P,root]} || D <- Content,A <- Attrs,P <- Parents] ++
        [{'#element#',[a,"click",A,[],root]} || A <- References ++ Attrs] ++
        [{'#element#',[tag,[],A,[],root]} || A <- [[bad],[{label,1}],bad]],
    Paragraphs = case M of
        xmerl_html -> [{p,[D,A,[],root]} || D <- Content,A <- Attrs];
        xmerl_otpsgml -> [{p,[D,A,[],root]} || D <- Content,A <- Attrs];
        _ -> []
    end,
    Indent = case M of
        xmerl_xml_indent ->
            [{'#element#',[tag,D,[],P,root]} ||
                D <- [[["a"]|bad],[["a"],["b"]|bad],[["a"]]],P <- [[],bad,[bad|bad]]];
        _ -> []
    end,
    Pairs = [{'#xml-inheritance#',[]}] ++ [{F,[T]} || F <- Functions,T <- Text] ++
        Root ++ Elements ++ Paragraphs ++ Indent,
    xml_direct_cases(M,Pairs).
