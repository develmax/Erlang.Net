// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void AddAsync(int arity, Func<CerlCall, ValueTask<Term>> operation, params string[] names)
            {
                foreach (string name in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(new CerlCall(context, name, args), operation)
                    );
            }

            void Add(int arity, Func<CerlCall, Term> operation, params string[] names)
                => AddAsync(arity, call => ValueTask.FromResult(operation(call)), names);

            Add(
                1,
                CerlAccess.Get,
                AliasPat,
                AliasVar,
                ApplyArgs,
                ApplyArity,
                ApplyOp,
                AtomVal,
                BinarySegments,
                BitstrFlags,
                BitstrSize,
                BitstrType,
                BitstrUnit,
                BitstrVal,
                CallArgs,
                CallArity,
                CallModule,
                CallName,
                CaseArg,
                CaseArity,
                CaseClauses,
                CatchBody,
                CharVal,
                ClauseArity,
                ClauseBody,
                ClauseGuard,
                ClausePats,
                Concrete,
                FloatVal,
                FnameArity,
                FnameId,
                FunArity,
                FunBody,
                FunVars,
                IntVal,
                LetArg,
                LetArity,
                LetBody,
                LetVars,
                LetrecBody,
                LetrecDefs,
                LetrecVars,
                MapPairKey,
                MapPairOp,
                MapPairVal,
                ModuleAttrs,
                ModuleDefs,
                ModuleExports,
                ModuleName,
                ModuleVars,
                PrimopArgs,
                PrimopArity,
                PrimopName,
                ReceiveAction,
                ReceiveClauses,
                ReceiveTimeout,
                RecordArg,
                RecordEs,
                RecordId,
                RecordPairKey,
                RecordPairVal,
                SeqArg,
                SeqBody,
                StringVal,
                TryArg,
                TryBody,
                TryEvars,
                TryHandler,
                TryVars,
                ValuesArity,
                ValuesEs,
                VarName
            );
            Add(0, CerlConstruct.Create, CNil);
            Add(
                1,
                CerlConstruct.Create,
                Abstract,
                AnnCNil,
                CBinary,
                CCatch,
                CChar,
                CFloat,
                CInt,
                CReceive,
                CString,
                CTuple,
                CTupleSkel,
                CValues,
                CVar
            );
            Add(
                2,
                CerlConstruct.Create,
                AnnAbstract,
                AnnCBinary,
                AnnCCatch,
                AnnCChar,
                AnnCFloat,
                AnnCInt,
                AnnCReceive,
                AnnCString,
                AnnCTuple,
                AnnCTupleSkel,
                AnnCValues,
                AnnCVar,
                CAlias,
                CApply,
                CCase,
                CClause,
                CCons,
                CConsSkel,
                CFname,
                CFun,
                CLetrec,
                CPrimop,
                CRecord,
                CRecordPair,
                CSeq,
                UpdateCBinary,
                UpdateCCatch,
                UpdateCFname,
                UpdateCTuple,
                UpdateCTupleSkel,
                UpdateCValues,
                UpdateCVar
            );
            Add(
                3,
                CerlConstruct.Create,
                AnnCAlias,
                AnnCApply,
                AnnCCase,
                AnnCClause,
                AnnCCons,
                AnnCConsSkel,
                AnnCFname,
                AnnCFun,
                AnnCLetrec,
                AnnCPrimop,
                AnnCRecordPair,
                AnnCSeq,
                CBitstr,
                CCall,
                CClause,
                CLet,
                CModule,
                CReceive,
                UpdateCAlias,
                UpdateCApply,
                UpdateCCase,
                UpdateCCons,
                UpdateCConsSkel,
                UpdateCFname,
                UpdateCFun,
                UpdateCLetrec,
                UpdateCPrimop,
                UpdateCRecordPair,
                UpdateCSeq
            );
            Add(
                4,
                CerlConstruct.Create,
                AnnCCall,
                AnnCClause,
                AnnCLet,
                AnnCModule,
                AnnCReceive,
                AnnCRecord,
                CBitstr,
                CModule,
                UpdateCCall,
                UpdateCClause,
                UpdateCLet,
                UpdateCReceive,
                UpdateCRecord
            );
            Add(
                5,
                CerlConstruct.Create,
                AnnCBitstr,
                AnnCModule,
                CBitstr,
                CTry,
                UpdateCBitstr,
                UpdateCModule
            );
            Add(
                6,
                CerlConstruct.Create,
                AnnCBitstr,
                AnnCTry,
                UpdateCBitstr,
                UpdateCTry
            );
            Add(
                1,
                CerlMaps.Apply,
                CMap,
                CMapPattern,
                MapArg,
                MapEs
            );
            Add(
                2,
                CerlMaps.Apply,
                AnnCMap,
                AnnCMapPattern,
                CMap,
                CMapPair,
                CMapPairExact
            );
            Add(
                3,
                CerlMaps.Apply,
                AnnCMap,
                UpdateCMap
            );
            Add(
                4,
                CerlMaps.Apply,
                AnnCMapPair,
                UpdateCMapPair
            );
            Add(
                1,
                CerlPredicates.Test,
                IsCAlias,
                IsCApply,
                IsCAtom,
                IsCBinary,
                IsCBitstr,
                IsCCall,
                IsCCase,
                IsCCatch,
                IsCChar,
                IsCClause,
                IsCCons,
                IsCFloat,
                IsCFname,
                IsCFun,
                IsCInt,
                IsCLet,
                IsCLetrec,
                IsCList,
                IsCMap,
                IsCMapEmpty,
                IsCMapPattern,
                IsCModule,
                IsCNil,
                IsCPrimop,
                IsCReceive,
                IsCRecord,
                IsCSeq,
                IsCString,
                IsCTry,
                IsCTuple,
                IsCValues,
                IsCVar,
                IsData,
                IsLeaf,
                IsLiteral,
                IsLiteralTerm,
                IsPrintChar,
                IsPrintString
            );
            Add(
                1,
                Annotation,
                FromRecords,
                GetAnn,
                ToRecords,
                NodeType
            );
            Add(
                2,
                Annotation,
                AddAnn,
                CopyAnn,
                SetAnn
            );
            Add(
                1,
                CerlData.Read,
                ConsHd,
                ConsTl,
                DataArity,
                DataEs,
                DataType,
                TupleArity,
                TupleEs
            );
            Add(
                2,
                CerlData.Create,
                MakeData,
                MakeDataSkel
            );
            Add(
                3,
                CerlData.Create,
                AnnMakeData,
                AnnMakeDataSkel,
                UpdateData,
                UpdateDataSkel
            );
            Add(
                1,
                CerlLists.Apply,
                ListElements,
                ListLength,
                MakeList
            );
            Add(
                2,
                CerlLists.Apply,
                AnnMakeList,
                MakeList,
                UpdateList
            );
            Add(
                3,
                CerlLists.Apply,
                AnnMakeList,
                UpdateList
            );
            Add(1, CerlTree.Apply, Subtrees);
            Add(
                2,
                CerlTree.Apply,
                MakeTree,
                UpdateTree
            );
            Add(
                3,
                CerlTree.Apply,
                AnnMakeTree,
                UpdateTree
            );
            Add(
                1,
                CerlPatterns.Variables,
                ClauseVars,
                PatListVars,
                PatVars
            );
            Add(
                1,
                CerlLiterals.Fold,
                FoldLiteral,
                UnfoldLiteral
            );
            AddAsync(1, CerlAccess.BitSize, BitstrBitsize);
            AddAsync(
                1,
                CerlLiterals.Convert,
                AtomLit,
                AtomName,
                CAtom,
                CharLit,
                FloatLit,
                IntLit,
                StringLit
            );
            AddAsync(2, CerlLiterals.Convert, AnnCAtom);
            AddAsync(1, CerlMeta.Build, Meta);
        });

    private static async ValueTask<Term> Invoke(CerlCall call, Func<CerlCall, ValueTask<Term>> operation)
    {
        using var tail = call.Context.EnterSourceTailCall(Module, call.Name);

        return await operation(call);
    }

    private static Term Annotation(CerlCall call)
    {
        switch (call.Name)
        {
            case NodeType:
                return Term.A(RequireKind(call.Context, call[0]));
            case ToRecords or FromRecords:
                return call[0];
            case GetAnn:
                return call.Annotation(call[0]);
            case SetAnn:
                return call.Annotate(call[0], call[1]);
            case CopyAnn:
                return call.Annotate(call[1], call.Annotation(call[0]));
            case AddAnn:
                Term annotations = call.Annotation(call[1]);
                Term cursor = call[0];
                List<Term> prefix = [];
                while (cursor is Cons cell)
                {
                    prefix.Add(cell.Head);
                    cursor = cell.Tail;
                }
                if (cursor is not Nil)
                    throw call.BadArgument(
                        347,
                        ErlangOperators.Append,
                        call[0],
                        annotations
                    );

                return call.Annotate(call[1], Cons.From(prefix, annotations));
            default:
                throw new ArgumentOutOfRangeException(nameof(call));
        }
    }
}
