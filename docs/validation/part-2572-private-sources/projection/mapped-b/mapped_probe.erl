-module(mapped_probe).
            -export([products/1, render/1, nested/3, captured/2, run/4, unchecked/1]).
            products(Xs) -> [{first_of(X),second_of(X)} || X <- Xs].
            first_of(fail) -> erlang:error(first_failed);
            first_of(X) -> {id,X}.
            second_of(fail) -> erlang:error(second_failed);
            second_of(X) -> X.
            render(Xs) ->
                Pairs = [{first_of(X),second_of(X)} || X <- Xs],
                labels(Pairs).
            labels(Pairs) ->
                [[{node,[{text,[{ref,combine(A,B)},{other,x}],[B]}]}] || {A,B} <- Pairs].
            unchecked(Pairs) ->
                [[{node,[{text,[{ref,combine(A,B)},{other,x}],[B]}]}] || {A,B} <- Pairs].
            combine(A,B) -> {A,B}.
            captured(Xs,S) ->
                pick([X || X <- Xs],S).
            pick(Xs,S) ->
                [[marker,{item,[{ref,combine(X,S)}],[second_of(X)]}] || X <- Xs].
            nested(X,S,Z) ->
                {root,[pre,{nested,[a,{child,[X]},b] ++ S},stop,Z,done]}.
            run(Xs,K,Env,Options) ->
                T = pick_option(title,Options,default),
                C = setting(Options),
                Ps = [{first_of(X),second_of(X)} || X <- Xs],
                header(K,T),
                values(K,Ps,T,C),
                frame(K,[],T,C,Options),
                overview(K,T,Env,Options),
                finish(K,Options).
            pick_option(title,opts,default) -> title_value.
            setting(opts) -> css.
            header(key,title_value) -> ok.
            values(key,[{{id,n},n}],title_value,css) -> ok.
            frame(key,[],title_value,css,opts) -> ok.
            overview(key,title_value,env,opts) -> ok.
            finish(key,opts) -> complete.
