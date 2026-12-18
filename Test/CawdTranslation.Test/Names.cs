namespace CSharpV.Cawd.Translation.Test;

using CSharpV.Cawd.Translation.Core;

internal static class Names
{
    public static string Get(IdentifierKind kind, string fullIdentifier)
    {
        using NameTable Table = new();
        return Table.GetName(kind, fullIdentifier);
    }
}
