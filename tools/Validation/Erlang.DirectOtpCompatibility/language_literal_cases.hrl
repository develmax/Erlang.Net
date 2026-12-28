writer_inputs() ->
    Codes = [-1,0,1,7,8,9,10,11,12,13,14,27,31,32,33,34,36,39,64,92,126,127,128,159,160,191,
             215,223,247,255,256,16#d7ff,16#d800,16#dfff,16#e000,16#fffd,16#fffe,16#ffff,
             16#10000,16#1f642,16#10ffff,16#110000,1 bsl 80],
    Bad = [1.0,invalid,{},[],[a],[97|tail],<<>>,#{},[97,98,xyz,99],[[]]],
    Samples = [[],[1|tail],"alpha",[97,98,99,92,34,39],"λ😀",[[1],[2,3],[[4]],[]],
               [["abc"],"λ😀"],[[1|a]],"line\nbreak",Codes,[-3,-2],[300,400],[[98],5|bad]]
              ++ Bad ++ [[C] || C <- Codes],
    Chars = [{F,[N]} || F <- [write_char,write_unicode_char,write_char_as_latin1,write_latin1_char],
                       N <- Codes ++ Bad],
    Checks = [char_list,deep_char_list,latin1_char_list,deep_latin1_char_list,
              deep_unicode_char_list,printable_unicode_list,printable_latin1_list],
    Strings = [write_string,write_latin1_string,write_string_as_latin1],
    Text = [{F,[Chars0]} || F <- Checks ++ [write_unicode_string|Strings],Chars0 <- Samples] ++
           [{F,[String,Q]} || F <- Strings,Q <- [34,39,92,[],256,0],
                              String <- [[],[0,34,39,92,65,256],[92,39],[-1],[98|bad]]],
    Atoms = [ok,'','after','cond','maybe','else','unless','ifn','div','not',abc42,'a_b@c','_h',
             'Capital','foo bar',list_to_atom([97,39,98]),list_to_atom([201,92]),'λ','😀','÷','ß',
             'á','ÿ','À','Æ','aÁ','a÷','a×','aλ','a😀','a0','abc\n'],
    Names = [{F,[V]} || F <- [write_atom,write_atom_as_latin1],V <- Atoms ++ Bad] ++
            [{quote_atom,[Atom,atom_to_list(Atom)]} || Atom <- Atoms] ++
            [{quote_atom,[X,Y]} || X <- [ok,'if',0],Y <- [bad,[],[bad],[97,bad],[97|bad],[97,98|tail]]],
    Terms = [[],{},[1],[1,2.0,foo],[1,2|bar],{two,[]},{{a},b,{c,d}},0,1.0,-0.0,-12.5,1 bsl 90,
             #{},#{hello => 2},#{3 => [1,2],2 => true,44 => #{1 => 2}},<<>>,<<97,98,99>>,
             <<17:5>>,<<199,23,7:3>>,<<9:85>>,<<0:1032>>,#{0 => a,0.0 => b}] ++ Atoms,
    Chars ++ Text ++ Names ++ [{write,[V]} || V <- Terms].

preprocessor_inputs() ->
    Binaries = [<<>>,<<"%% coding: latin-1">>,<<"%% coding: utf-8">>,<<"% coding = UTF-8\n">>,
                <<"coding: utf-8">>,<<"%Coding: utf-8">>,<<"% coding :   LaTiN-1">>,
                <<"%% coding: latin1">>,<<"%% coding: latin-1-extra">>,<<"%% coding: latin-10">>,
                <<"%% coding: utf8">>,<<"%% coding: utf-8-xyz">>,<<"%% coding: utf-8!">>,
                <<"%% coding: utf-8abc">>,<<"%% coding: utf-8 ",0,255>>,
                <<"x\n%% coding: utf-8">>,<<"x\nx\n%% coding: latin-1\n">>,
                <<"x\n% coding: utf-8\n% coding: latin-1">>,<<"x\rcoding: utf-8">>,
                <<" x % codin gcoding=latin-1">>,<<"% coding : foo %% coding: utf-8">>,
                <<"% coding?coding: utf-8">>,<<"% coding\t: utf-8">>,<<"% coding:\tutf-8">>,
                <<"# coding=latin-1\n%% coding: utf-8">>,<<"%\ncoding: utf-8">>,
                <<"%coding: UTF-8\n">>,<<"%ccoding:utf-8">>,<<"%coding coding: utf-8">>,
                <<"% coding= utf-">>,<<"% coding - utf-8">>,<<"% coding : utf-8">>,
                <<"<!-- coding: utf-8 -->">>,<<0:4096,"% coding: UTF-8">>,<<"% cod">>],
    Bad = [<<1:1>>,<<"%coding: latin-1",1:1>>,bad,[],#{},0,{}],
    Inputs = Binaries ++ Bad,
    Options = [[],[in_comment_only],[{in_comment_only,false}],[{in_comment_only,true}],
               [{in_comment_only,bad}],[{in_comment_only,true},{in_comment_only,false}],bad,[other|tail]],
    Encodings = [{default_encoding,[]}] ++
                [{encoding_to_string,[V]} || V <- [utf8,latin1,unicode,'UTF-8',bad,[],1]] ++
                [{read_encoding_from_binary,[Input]} || Input <- Inputs] ++
                [{read_encoding_from_binary,[Input,Opt]} || Opt <- Options,Input <- Inputs],
    Field = {record_field,5,{atom,5,hello}},
    Typed = {typed_record_field,Field,{type,5,integer,[]}},
    Old = {attribute,1,record,{hello,[Field]}},
    Type = {attribute,1,type,{{record,hello},[Typed],[]}},
    Other = {attribute,2,type,{{record,hello},[Typed],[]}},
    Type2 = {attribute,1,type,{{record,others},[Typed],[]}},
    NotType = {attribute,1,type,{{record,hello},[Typed],[{var,1,'X'}]}},
    Fields = [[],[Field],[Typed],[Field,Typed],[Typed,Field,Typed],[Typed|bad],[Field|bad],
              [{typed_record_field,a}],[{typed_record_field,a,b}],[1,2,3],bad,2,{}],
    Forms = [[],[Old],[Type],[Type,Old],[Old,Type],[Old,Other],[Old,Type2],[Old,NotType],
             [a,Old,Type,b,Other],[Old,Type|bad],[Old|bad],[Type|bad],[a,b,c|bad],bad,[],0],
    Encodings ++ [{normalize_typed_record_fields,[Value]} || Value <- Fields] ++
                 [{restore_typed_record_fields,[Value]} || Value <- Forms].
