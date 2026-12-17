namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using Microsoft.CodeAnalysis;

/// <content>
/// Translates the nullable forms of the type parameters that the declaration of a method without source uses with the <c>?</c> annotation, and their type
/// arguments in calls (see the Nullable Type Parameters section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // <<typeArguments>> of a call of a method that has no type parameters, such as an accessor: the type arguments of its nullable forms in angle brackets, or
    // nothing.
    private void WriteAccessorTypeArguments(DafnyWriter writer, IMethodSymbol method, Counterpart counterpart, Location location)
    {
        List<NullableForm> FormList = Analysis.GetNullableForms(method, location);

        if (FormList.Count == 0)
            return;

        writer.Write("<", counterpart);
        Types.WriteNullableTypeArguments(writer, method, FormList, counterpart, location);
        writer.Write(">", counterpart);
    }
}
