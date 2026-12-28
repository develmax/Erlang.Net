%% xmerl_uri performs local string operations only, with no network I/O.
uri_cases(M) ->
    Address = ["example.test","EXAMPLE.TEST","localhost","a-b.test","a.b.","1.2.3.4",
               "255.0.0.1","[::1]","a","_","-","",":0","example.test:443",
               "example.test:","example.test:abc","example.test:65536"],
    Suffix = ["","/","/doc","/a;b/c","?k=v","#frag","/a?x=1&y=2","/a/b#c",
              "/a%20b","/x%","/x%0g","/x y","//"],
    Values = [[],bad,{},12,<<"file:a">>,"file:a","mailto:x@example.test","z:/a","X:Y",
              "x+1.2:a","11:text","a","a ","a/b","a:","http","ftp:","http:root",
              "ftp://example.test/file","ftp://user@example.test/a","ftp://a:b@example.test/",
              "sip:a@example.test","sips:example.test:5061;p=1","sms:+123","sms:1,2?body=a",
              "sms:","sip:","http://","https://","https:////",[97|bad],[97,58|bad],
              "http://a/" ++ [32.5],"http://a/?" ++ [32.5],"http://a/" ++ [1.0]],
    Controls = lists:seq(0,127) ++ [-1,128,255,256,1 bsl 88,
              0.0,1.0,32.0,32.5,35.0,45.0,47.0,48.0,58.0,59.0,63.0,65.0,127.0,128.0],
    Paths = [Prefix ++ [C] || Prefix <- ["http://a/","http://a/?"], C <- Controls],
    Options = [";transport=tcp",";user=phone",";method=INVITE",";ttl=42",";maddr=test",";lr",
               ";other=val",";one;two",";lr;transport=udp;ttl=45","?subject=demo",";lr?x=y"],
    Session = [Scheme ++ ":" ++ User ++ "example.test:5061" ++ Option ||
                  Scheme <- ["sip","sips"],User <- ["","u@","u:p@"],Option <- Options],
    Invalid = ["sip:a@b@c","sip:a:b:c@host","sip:@host","sip:u@-","sip:[::1]",
               "sip:u@host:a","sips:a@host","ftp://:pass@host","ftp://name:pa:ss@host",
               "http://a/" ++ [0,1,32,31],"http://a/" ++ [$%, $0, $A]],
    Pairs = [{parse,[URI]} || URI <- Values ++ Paths ++ Session ++ Invalid] ++
        [{parse,[Scheme ++ "://" ++ Host ++ Tail]} ||
         Scheme <- ["http","https","ftp"],Host <- Address,Tail <- Suffix] ++
        [{resolve,[Base,Relative]} || Base <- ["http://example.test/root","file:/x",bad],
                                     Relative <- [[], "leaf","../sibling","/a",bad]],
    xml_direct_cases(M,Pairs).
