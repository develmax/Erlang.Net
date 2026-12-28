// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;

namespace Erlang;

internal static class SofsModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] operations)
            {
                foreach (string name in operations)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(new SofsCall(context, name, args))
                    );
            }

            Add(0, EmptySet);
            Add(
                1,
                Function,
                CanonicalRelation,
                Converse,
                DigraphToFamily,
                Domain,
                FamToRel,
                Family,
                FamilyDomain,
                FamilyField,
                FamilyIntersection,
                FamilyRange,
                FamilyToDigraph,
                FamilyToRelation,
                FamilyUnion,
                Field,
                FromSets,
                FromTerm,
                Intersection,
                IntersectionOfFamily,
                Inverse,
                IsFunction,
                IsEmptySet,
                IsSet,
                IsSofsSet,
                IsType,
                NoElements,
                Partition,
                Product,
                RelationRange,
                RelToFam,
                Relation,
                RelationToFamily,
                RelativeProduct,
                Set,
                StrictRelation,
                ToExternal,
                ToSets,
                TypeOf,
                Union,
                UnionOfFamily,
                WeakRelation
            );
            Add(
                2,
                Function,
                Composite,
                ConstantFunction,
                Difference,
                DigraphToFamily,
                Drestriction,
                Family,
                FamilyDifference,
                FamilyIntersection,
                FamilyProjection,
                FamilySpecification,
                FamilyToDigraph,
                FamilyUnion,
                FromExternal,
                FromTerm,
                Image,
                Intersection,
                InverseImage,
                IsDisjoint,
                IsEqual,
                IsSubset,
                MultipleRelativeProduct,
                Partition,
                PartitionFamily,
                Product,
                Projection,
                Relation,
                RelativeProduct,
                RelativeProductOne,
                Restriction,
                Set,
                Specification,
                Substitution,
                SymmetricDifference,
                SymmetricPartition,
                Union
            );
            Add(
                3,
                Drestriction,
                Extension,
                Partition,
                Restriction
            );
            Add(4, Join);
        });

    private static async ValueTask<Term> Invoke(SofsCall call)
    {
        using var tail = call.Context.EnterSourceTailCall(Module, call.Name);
        switch (call.Name)
        {
            case Function or Family or EmptySet or FromExternal or FromSets or FromTerm or IsType or Set or Relation:
                return SofsConstruct.Build(call);
            case RelToFam or RelationToFamily or Domain or RelationRange or Field or RelativeProduct or RelativeProductOne or Converse
                or Image or InverseImage or StrictRelation or WeakRelation or Extension or IsFunction or Composite or Inverse:
                return SofsRelations.Apply(call);
            case MultipleRelativeProduct or Join:
                return SofsProducts.Apply(call).Export();
            case Specification or FamilySpecification:
                return await SofsCallbacks.Filter(call);
            case FamilyProjection:
                return await SofsCallbacks.FamilyMap(call);
            case Restriction or Drestriction or Projection or Substitution or Partition or PartitionFamily:
                return await SofsProjection.Apply(call);
            case FamToRel or FamilyToRelation or UnionOfFamily or IntersectionOfFamily or FamilyUnion or FamilyIntersection
                or FamilyDomain or FamilyRange or FamilyField or FamilyDifference:
                return SofsFamilies.Apply(call);
            case FamilyToDigraph:
                return await SofsDigraph.Create(call);
            case DigraphToFamily:
                return await SofsDigraph.Read(call);
            default:
                return SofsBasic.Apply(call);
        }
    }
}
