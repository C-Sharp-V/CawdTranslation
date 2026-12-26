namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using CSharpV.Cawd.Translation.Core;

internal static class TestFramework
{
    public const string CatalogVersion = "3.0.1";
    public const string ReferencePackVersion = "10.0.14";
    public const string RuntimeAssembly = "System.Runtime";
    public const string CollectionsAssembly = "System.Collections";
    public const string NoContractAssembly = "Sample.NoContracts";
    public const string ThreadingAssembly = "System.Threading";
    public const string ImmutableAssembly = "System.Collections.Immutable";
    public const string ExternalAssembly = "MpfrDotNet";
    public const string StringId = "T:System.String";
    public const string ObjectId = "T:System.Object";
    public const string ObjectReference = "System.Object";
    public const string Int32Id = "T:System.Int32";
    public const string DBNullId = "T:System.DBNull";
    public const string HashCodeId = "T:System.HashCode";
    public const string ListId = "T:System.Collections.Generic.List`1";
    public const string BitArrayId = "T:System.Collections.BitArray";
    public const string StringBuilderId = "T:System.Text.StringBuilder";
    public const string EventArgsId = "T:System.Diagnostics.Tracing.EventCommandEventArgs";
    public const string DisposableId = "T:System.IDisposable";
    public const string ExceptionId = "T:System.Exception";
    public const string InvalidOperationId = "T:System.InvalidOperationException";
    public const string StreamId = "T:System.IO.Stream";
    public const string ActionId = "T:System.Action";
    public const string ActionOfTId = "T:System.Action`1";
    public const string MonitorId = "T:System.Threading.Monitor";
    public const string VersionId = "T:System.Version";
    public const string TypeId = "T:System.Type";
    public const string ImmutableArrayId = "T:System.Collections.Immutable.ImmutableArray`1";
    public const string ReadOnlySpanId = "T:System.ReadOnlySpan`1";
    public const string WritableSpanId = "T:System.Span`1";
    public const string VersionLessThanId = "M:System.Version.op_LessThan(System.Version,System.Version)";
    public const string SubstringId = "M:System.String.Substring(System.Int32)";
    public const string StringEqualityId = "M:System.String.op_Equality(System.String,System.String)";
    public const string StringInequalityId = "M:System.String.op_Inequality(System.String,System.String)";
    public const string ConcatId = "M:System.String.Concat(System.String,System.String)";
    public const string StringLengthId = "M:System.String.get_Length";
    public const string IsNullOrWhiteSpaceId = "M:System.String.IsNullOrWhiteSpace(System.String)";
    public const string SubstringRangeId = "M:System.String.Substring(System.Int32,System.Int32)";
    public const string CharsId = "M:System.String.get_Chars(System.Int32)";
    public const string ListGetItemId = "M:System.Collections.Generic.List`1.get_Item(System.Int32)";
    public const string ListGetCapacityId = "M:System.Collections.Generic.List`1.get_Capacity";
    public const string ListInsertRangeId = "M:System.Collections.Generic.List`1.InsertRange(System.Int32,System.Collections.Generic.IEnumerable{`0})";
    public const string ListAddId = "M:System.Collections.Generic.List`1.Add(`0)";

    // The names that the translation library gives to the parameter of List<T>.Add and to the type parameter of List<T>, used in the clauses of Add.
    public static readonly string ListAddItem = Names.Get(IdentifierKind.Parameter, $"{ListAddId}/item");
    public static readonly string ListElementType = Names.Get(IdentifierKind.TypeParameter, $"{ListId}/T");

    public static FrameworkManifest CreateManifest()
        => new(CatalogVersion,
               ReferencePackVersion,
               [RuntimeAssembly, CollectionsAssembly],
               [new(ExternalAssembly, [new Version(1, 1, 1, 18), new Version(1, 1, 2, 19)])],
               [new(RuntimeAssembly, new Version(10, 0, 0, 0)), new(CollectionsAssembly, new Version(10, 0, 0, 0)), new(NoContractAssembly, null), new(ThreadingAssembly, null), new(ImmutableAssembly, null)],
               [
                   CreateType(StringId, RuntimeAssembly, ObjectReference) with { IsCollection = true, ElementsReadsNoState = true },
                   CreateType(ObjectId, RuntimeAssembly, null),
                   CreateType(Int32Id, RuntimeAssembly, null),
                   CreateType(DBNullId, RuntimeAssembly, ObjectReference),
                   CreateType(HashCodeId, RuntimeAssembly, null) with { IsModeled = true },
                   CreateType(ListId, CollectionsAssembly, ObjectReference) with { IsCollection = true, IsDerivable = true, Interfaces = ["System.Collections.Generic.IReadOnlyList{`0}"] },
                   CreateType(BitArrayId, CollectionsAssembly, ObjectReference),
                   CreateType(StringBuilderId, NoContractAssembly, ObjectReference),
                   CreateType(EventArgsId, RuntimeAssembly, ObjectReference),
                   CreateType(DisposableId, RuntimeAssembly, null),
                   CreateType(ExceptionId, RuntimeAssembly, ObjectReference) with { IsDerivable = true },
                   CreateType(InvalidOperationId, RuntimeAssembly, "System.Exception") with { IsDerivable = true },
                   CreateType(StreamId, RuntimeAssembly, ObjectReference),
                   CreateType(MonitorId, ThreadingAssembly, null),
                   CreateType(VersionId, RuntimeAssembly, ObjectReference),
                   CreateType(TypeId, RuntimeAssembly, ObjectReference),
                   CreateType(ImmutableArrayId, ImmutableAssembly, null) with { IsCollection = true, ElementsReadsNoState = true, HasDefault = true },
                   CreateType(ReadOnlySpanId, RuntimeAssembly, null) with { IsCollection = true, IsModeled = true, HasDefault = true },
                   CreateType(WritableSpanId, RuntimeAssembly, null) with { IsCollection = true, IsModeled = true, HasDefault = true },
                   CreateType(ActionId, RuntimeAssembly, null) with { IsModeled = true },
                   CreateType(ActionOfTId, RuntimeAssembly, null) with { IsModeled = true },
               ],
               [new(SubstringId, ReadsNoState: true, HasBody: true), new(ListGetItemId, ReadsNoState: false, HasBody: true), new(StringEqualityId, ReadsNoState: true, HasBody: true), new(StringInequalityId, ReadsNoState: true, HasBody: true), new(ConcatId, ReadsNoState: true, HasBody: true), new(StringLengthId, ReadsNoState: true, HasBody: true), new(IsNullOrWhiteSpaceId, ReadsNoState: true, HasBody: true), new(SubstringRangeId, ReadsNoState: true, HasBody: true), new(CharsId, ReadsNoState: true, HasBody: true), new(VersionLessThanId, ReadsNoState: true, HasBody: true), new("M:System.ReadOnlySpan`1.get_Length", ReadsNoState: true, HasBody: true), new("M:System.ReadOnlySpan`1.get_IsEmpty", ReadsNoState: true, HasBody: true), new("M:System.ReadOnlySpan`1.get_Item(System.Int32)", ReadsNoState: false, HasBody: true), new("M:System.ReadOnlySpan`1.Slice(System.Int32)", ReadsNoState: true, HasBody: true), new("M:System.ReadOnlySpan`1.Slice(System.Int32,System.Int32)", ReadsNoState: true, HasBody: true), new("M:System.Span`1.get_Length", ReadsNoState: true, HasBody: true), new("M:System.Span`1.get_IsEmpty", ReadsNoState: true, HasBody: true), new("M:System.Span`1.get_Item(System.Int32)", ReadsNoState: false, HasBody: true), new("M:System.Span`1.Slice(System.Int32)", ReadsNoState: true, HasBody: true), new("M:System.Span`1.Slice(System.Int32,System.Int32)", ReadsNoState: true, HasBody: true)],
               [new(ListAddId, [$"ensures Elements() == old(Elements()) + [{ListAddItem}]", $"ensures forall x: {ListElementType} :: x in old(Elements()) ==> x in Elements()"])],
               [ListGetCapacityId, ListInsertRangeId, .. UnsupportedMemberList]);

    // The members of System.Object and System.Exception whose declaration cannot be generated, since they use types that are not supported or not declared.
    private static readonly string[] UnsupportedMemberList =
    [
        "M:System.Object.Equals(System.Object)",
        "M:System.Object.GetHashCode",
        "M:System.Object.GetType",
        "M:System.Exception.get_TargetSite",
        "M:System.Exception.get_Data",
        "M:System.Exception.GetBaseException",
        "M:System.Exception.get_InnerException",
        "M:System.Exception.get_HelpLink",
        "M:System.Exception.set_HelpLink(System.String)",
        "M:System.Exception.get_Source",
        "M:System.Exception.set_Source(System.String)",
        "M:System.Exception.GetObjectData(System.Runtime.Serialization.SerializationInfo,System.Runtime.Serialization.StreamingContext)",
        "M:System.Exception.get_HResult",
        "M:System.Exception.set_HResult(System.Int32)",
        "M:System.Exception.GetType",
        "M:System.Exception.get_StackTrace",
    ];

    public static FrameworkDescription CreateDescription()
        => new(CreateManifest());

    public static JsonObject ToJson(FrameworkManifest manifest)
        => new()
        {
            ["CatalogVersion"] = manifest.CatalogVersion,
            ["ReferencePackVersion"] = manifest.ReferencePackVersion,
            ["RuntimeAssemblies"] = ToJson(manifest.RuntimeAssemblies),
            ["ExternalAssemblies"] = new JsonArray([.. manifest.ExternalAssemblies.Select(ToJson)]),
            ["Assemblies"] = new JsonArray([.. manifest.Assemblies.Select(ToJson)]),
            ["Types"] = new JsonArray([.. manifest.Types.Select(ToJson)]),
            ["Functions"] = new JsonArray([.. manifest.Functions.Select(ToJson)]),
            ["MemberClauses"] = new JsonArray([.. manifest.MemberClauses.Select(ToJson)]),
            ["ExcludedMethods"] = ToJson(manifest.ExcludedMethods),
        };

    public static MemoryStream ToStream(JsonNode node)
        => ToStream(node.ToJsonString());

    public static MemoryStream ToStream(string text)
        => new(Encoding.UTF8.GetBytes(text));

    private static ManifestType CreateType(string id, string assembly, string? baseClass)
        => new(id, assembly, baseClass, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false);

    private static JsonArray ToJson(ImmutableArray<string> items)
        => new([.. items.Select(p => (JsonNode?)JsonValue.Create(p))]);

    private static JsonNode ToJson(ManifestExternalAssembly assembly)
        => new JsonObject
        {
            ["Name"] = assembly.Name,
            ["Versions"] = ToJson([.. assembly.Versions.Select(p => p.ToString())]),
        };

    private static JsonNode ToJson(ManifestAssembly assembly)
        => new JsonObject
        {
            ["Name"] = assembly.Name,
            ["ContractVersion"] = assembly.ContractVersion?.ToString(),
        };

    private static JsonNode ToJson(ManifestType type)
        => new JsonObject
        {
            ["Id"] = type.Id,
            ["Assembly"] = type.Assembly,
            ["BaseClass"] = type.BaseClass,
            ["Interfaces"] = ToJson(type.Interfaces),
            ["IsCollection"] = type.IsCollection,
            ["ElementsReadsNoState"] = type.ElementsReadsNoState,
            ["IsDerivable"] = type.IsDerivable,
            ["IsModeled"] = type.IsModeled,
            ["HasDefault"] = type.HasDefault,
        };

    private static JsonNode ToJson(ManifestMemberClauses member)
        => new JsonObject
        {
            ["Id"] = member.Id,
            ["Clauses"] = ToJson(member.Clauses),
        };

    private static JsonNode ToJson(ManifestFunction function)
        => new JsonObject
        {
            ["Id"] = function.Id,
            ["ReadsNoState"] = function.ReadsNoState,
            ["HasBody"] = function.HasBody,
            ["HasPrecondition"] = function.HasPrecondition,
        };
}
