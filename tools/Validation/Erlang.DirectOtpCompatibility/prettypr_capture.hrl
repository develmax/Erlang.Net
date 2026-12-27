%% Public constructors, width boundaries, nested choices and failure terms.
prettypr_cases(M) ->
    Zero = M:empty(),
    Empty = M:text(""),
    Text = M:text("value"),
    Word = M:text("hello"),
    Asian = M:text([16#65E5,16#672C,16#1F642]),
    Mark = M:null_text("<b>"),
    Atoms = [Zero,Empty,Word,Text,Asian,Mark],
    Strings = ["","\t","\n","single"," a\tb c\n d ","  \n \t  ",[16#65E5,16#1F642],["a","b"],[[1]|tail],
               <<"a">>,bad,{},#{},0,0.0,[bad],[a|b]],
    Indents = [-3,0,1,4,1.0,wrong],
    Forms = [{empty,[]}] ++ [{F,[S]} || F <- [text,null_text,text_par],S <- Strings] ++
        [{text_par,[S,N]} || S <- Strings,N <- Indents] ++
        [{F,[A,B]} || A <- Atoms,B <- Atoms,F <- [above,beside,follow]] ++
        [{follow,[Text,Word,N]} || N <- Indents] ++
        [{nest,[N,A]} || N <- Indents,A <- Atoms] ++
        [{F,[A]} || A <- Atoms,F <- [break,floating]] ++
        [{floating,[Word,H,V]} || H <- Indents,V <- Indents] ++
        [{F,[Ds]} || F <- [sep,par],Ds <- [[],[Empty],[Word,Text],Atoms,[Text|bad],bad]] ++
        [{par,[Atoms,N]} || N <- Indents],
    A = M:floating(Word,1,2),
    B = M:floating(Text,1,1),
    C = M:floating(Asian,3,2),
    Floats = [Apply(X,Y) || X <- [A,B,C],Y <- [A,B,C],Apply <- [fun M:above/2,fun M:beside/2]],
    Nested = [M:above(M:nest(-2,M:break(Word)),Text), M:sep([M:above(Word,Text),Asian]),
              M:beside(M:nest(1,Mark),M:follow(Text,Asian,2)),M:par([Word,M:break(Empty),A],-2),
              M:above(M:sep(Atoms),M:sep([A,B,Mark])),M:beside(M:sep([Text,Word]),M:sep([A,C,Mark])),
              M:par(Atoms), M:sep(Atoms), M:text_par("a b c d e f",3),M:text_par(" abc d ef \tx ",-3),
              M:beside(M:above(Word,A),M:above(Zero,C)),M:above(M:beside(Word,A),M:beside(Asian,C)),
              M:beside(M:null_text("<i>"),M:beside(M:text("ok"),M:null_text("</i>")))],
    Faults = [bad,empty,[],{},[Text],{text,[]},{text,foo},{text,[a,1]},{float,bad,1,0},
              {nest,bad,Word},{sep,[],0,false},M:sep([Word,Text|bad]),M:par([bad]),
              M:beside(bad,Text),M:above(Word,bad),M:nest(wrong,Word)],
    Layouts = Atoms ++ Nested ++ Floats ++ Faults,
    Dimensions = [{0,0},{1,1},{4,3},{5,5},{10,9},{20,12},{80,65},{-1,-1},{8.5,5},{bad,wrong}],
    Cases = Forms ++ [{format,[D]} || D <- Layouts] ++
        [{format,[D,W]} || D <- Layouts,W <- [0,7,80]] ++
        [{F,[D,W,R]} || D <- Layouts,{W,R} <- Dimensions,F <- [best,format]],
    library_calls(M,Cases).
