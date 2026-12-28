// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;

namespace Erlang;

internal readonly record struct SofsCall(ProcessContext Context, string Name, IReadOnlyList<Term> Args)
{
    internal Term this[int index] => Args[index];
    internal int Arity => Args.Count;

    internal CollectionFrame At(int line) => new(
        Module,
        Name,
        Arity,
        line
    );

    internal ErlangException Clause() => At(ClauseLine(Name, Arity)).Clause(Context, Args);

    internal ErlangException Error(int line, string reason = ErlangErrorReasons.BadArgument)
        => At(line).Error(Context, Term.A(reason));

    internal ErlangException Mismatch(int line) => Error(line, TypeMismatch);

    internal SofsValue Read(int index, bool allowOrdered = false)
    {
        if (!SofsValue.TryRead(Args[index], out var result) || result.Ordered && !allowOrdered)
            throw Clause();

        return result;
    }

    private static int ClauseLine(string name, int arity) => (name, arity) switch
    {
        (FromTerm, 1) => 172,
        (FromTerm, 2) => 224,
        (FromExternal, 2) => 256,
        (EmptySet, 0) => 277,
        (IsType, 1) => 299,
        (Set, 1) => 312,
        (Set, 2) => 339,
        (FromSets, 1) => 392,
        (Relation, 1) => 435,
        (Relation, 2) => 473,
        (Function, 1) => 482,
        (Function, 2) => 511,
        (Family, 1) => 524,
        (Family, 2) => 554,
        (ToExternal, 1) => 583,
        (TypeOf, 1) => 627,
        (ToSets, 1) => 652,
        (NoElements, 1) => 682,
        (Specification, 2) => 722,
        (Union, 2) => 754,
        (Intersection, 2) => 777,
        (Difference, 2) => 801,
        (SymmetricDifference, 2) => 825,
        (SymmetricPartition, 2) => 856,
        (Product, 2) => 883,
        (Product, 1) => 914,
        (ConstantFunction, 2) => 950,
        (IsEqual, 2) => 981,
        (IsSubset, 2) => 1022,
        (IsSofsSet, 1) => 1053,
        (IsSet, 1) => 1083,
        (IsEmptySet, 1) => 1103,
        (IsDisjoint, 2) => 1131,
        (Union, 1) => 1163,
        (Intersection, 1) => 1195,
        (CanonicalRelation, 1) => 1227,
        (RelToFam, 1) => 1245,
        (RelationToFamily, 1) => 1266,
        (Domain, 1) => 1289,
        (RelationRange, 1) => 1311,
        (Field, 1) => 1339,
        (RelativeProduct, 1) => 1364,
        (RelativeProduct, 2) => 1422,
        (RelativeProductOne, 2) => 1463,
        (Converse, 1) => 1499,
        (Image, 2) => 1524,
        (InverseImage, 2) => 1555,
        (StrictRelation, 1) => 1585,
        (WeakRelation, 1) => 1612,
        (Extension, 3) => 1646,
        (IsFunction, 1) => 1694,
        (Restriction, 2) => 1723,
        (Drestriction, 2) => 1747,
        (Composite, 2) => 1775,
        (Inverse, 1) => 1830,
        (Restriction, 3) => 1867,
        (Drestriction, 3) => 1952,
        (Projection, 2) => 2046,
        (Substitution, 2) => 2136,
        (Partition, 1) => 2193,
        (Partition, 2) => 2216,
        (Partition, 3) => 2258,
        (MultipleRelativeProduct, 2) => 2345,
        (Join, 4) => 2376,
        (FamToRel, 1) => 2415,
        (FamilyToRelation, 1) => 2436,
        (FamilySpecification, 2) => 2467,
        (UnionOfFamily, 1) => 2501,
        (IntersectionOfFamily, 1) => 2526,
        (FamilyUnion, 1) => 2559,
        (FamilyIntersection, 1) => 2591,
        (FamilyDomain, 1) => 2622,
        (FamilyRange, 1) => 2649,
        (FamilyField, 1) => 2679,
        (FamilyUnion, 2) => 2702,
        (FamilyIntersection, 2) => 2725,
        (FamilyDifference, 2) => 2748,
        (PartitionFamily, 2) => 2785,
        (FamilyProjection, 2) => 2846,
        (FamilyToDigraph, 1) => 2874,
        (FamilyToDigraph, 2) => 2914,
        (DigraphToFamily, 1) => 2937,
        (DigraphToFamily, 2) => 2973,
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };
}
