%% Keep the legacy byte ranges and rejection behavior of the release.
%% Do not replace this code with a host Unicode conversion table.
ucs_cases(M) ->
    Boundaries = [-1,0,1,31,32,34,35,36,37,63,64,65,90,91,94,95,96,97,122,123,126,127,128,
                  159,160,161,164,255,256,16#7FF,16#800,16#7FFF,16#8000,16#D7FF,16#D800,
                  16#DBFF,16#DC00,16#DFFF,16#E000,16#FFFD,16#FFFE,16#FFFF,16#10000,
                  16#10FFFF,16#110000,16#1FFFFF,16#200000,16#3FFFFFF,16#4000000,
                  16#7FFFFFFF,16#80000000,1 bsl 128,0.0,1.5,bad,{},#{},<<1>>,[],[65]],
    Predicates = [is_iso10646,is_unicode,is_bmpchar,is_latin1,is_ascii,is_iso646_basic,
                  is_visible_latin1,is_visible_ascii],
    Encoders = [to_ucs4be,to_ucs4le,to_ucs2be,to_ucs2le,to_utf16be,to_utf16le,to_utf8],
    Sequences = [[0,65,255,256],[[],65,[16#10000,[16#10FFFF]]],[65,16#D800],
                 [[bad]],[1|bad],[65,66|bad],[65.0],lists:seq(0,255)],
    Fixed = [from_ucs4be,from_ucs4le,from_ucs2be,from_ucs2le,from_utf16be,from_utf16le],
    Prefix = [<<>>,<<0>>,<<0,65>>,<<65,0>>,<<0,65,0>>,<<0,0,0,65>>,<<65,0,0,0>>,
              <<0,0,0,65,1>>,<<16#D800:16,16#DC00:16>>,<<16#D800:16/little,16#DC00:16/little>>,
              <<16#DBFF:16,16#DFFF:16>>,<<16#DC00:16,16#D800:16>>,<<16#D800:16,65:16>>,
              <<16#D800:16>>,<<16#DFFF:16>>,<<16#FFFF:16>>,<<16#FFFE:16>>,
              <<16#7FFF:16>>,<<16#8000:16>>,<<16#80000000:32>>,<<16#FFFFFFFF:32>>,
              <<16#1F600:32>>,<<16#D800:32>>,<<16#FFFE:32>>,<<16#FFFF:32>>,<<1:7>>,
              [],[0,65],[0,[65]],[<<0>>,65],[0|<<65>>],[256],[0|bad],65,bad,{},#{}],
    Tails = [[],[last],improper,<<2>>],
    Legacy = [<<>>,<<"hello">>,lists:seq(0,255),list_to_binary(lists:seq(0,255)),[1|bad],
              [16#A4,16#A6,16#A8,16#B4,16#B8,16#BC,16#BD,16#BE],[-1,256,bad,{},<<0>>],bad],
    Utf8 = [<<0>>,<<127>>,<<128>>,<<16#C0,128>>,<<16#C2,128>>,<<16#DF,191>>,
            <<16#E0,128,128>>,<<16#E0,160,128>>,<<16#ED,160,128>>,<<16#EF,191,191>>,
            <<16#F0,144,128,128>>,<<16#F4,143,191,191>>,<<16#F7,191,191,191>>,
            <<16#F8,136,128,128,128>>,<<16#FE>>,<<16#FF>>,<<16#E2,130>>,<<16#C2>>,
            <<16#F0,144,128>>,<<1:5>>,[bad],[1,16#C2,128|bad]],
    Codecs = ['ansi_x3.4-1968','iso-ir-6','ansi_x3.4-1986','iso_646.irv:1991',ascii,'iso646-us',
              'us-ascii',us,ibm367,cp367,csascii,'iso-10646-utf-1',csiso10646utf1,
              'iso_646.basic:1983',ref,csiso646basic1983,'iso_8859-1:1987','iso-ir-100',
              'iso_8859-1','iso-8859-1',latin1,l1,ibm819,cp819,csisolatin1,'iso_8859-15',
              'iso-8859-15',latin9,'iso-10646-ucs-2',csunicode,'iso-10646-ucs-4',csucs4,
              'utf-16be','utf-16','utf-16le','utf-8',unknown,<<"utf-8">>,{invalid,charset}],
    Inputs = [[],65,164,-1,16#10000,[65],[164],[0,65],[0,0,0,65],[65,66,67],
              [65,256],[0|bad],bad,<<0,65>>,<<16#C2,128>>],
    Pairs = [{F,[N]} || F <- Predicates,N <- Boundaries] ++
        [{F,[N]} || F <- Encoders,N <- Boundaries ++ Sequences] ++
        [{F,[Input]} || F <- Fixed,Input <- Prefix] ++
        [{F,[Input,Tail]} || F <- Fixed,Input <- Prefix,Tail <- Tails] ++
        [{from_latin9,[I]} || I <- Legacy] ++
        [{from_utf8,[I]} || I <- Legacy ++ Utf8] ++
        [{F,[Input,Cs]} || F <- [to_unicode,is_incharset],Input <- Inputs,Cs <- Codecs] ++
        [{is_incharset,[[65|bad],'iso_646.basic:1983']}],
    Cases = library_calls(M,Pairs),
    %% Verify that all eleven released unary identities are actually
    %% referenced by the expected exception stacks in this fixture.
    Identities = lists:usort([Index || {_,_,_,_,{exception,_,_,Stack}} <- Cases,
                                      {lists,_,[Fun|_],_} <- Stack,
                                      is_function(Fun,1),
                                      {module,xmerl_ucs} <- [erlang:fun_info(Fun,module)],
                                      {index,Index} <- [erlang:fun_info(Fun,index)]]),
    Identities = lists:seq(0,10),
    Cases.
