namespace CSharpV.Cawd.Translation.Core;

/// <summary>
/// Specifies what an attribute applies to, since some attributes are ignored only on some targets.
/// </summary>
internal enum AttributeTarget
{
    /// <summary>
    /// A type other than an enum, a member, an accessor, a return value, a type parameter, a local function or a lambda.
    /// </summary>
    Other,

    /// <summary>
    /// An enum, which can have <see cref="System.FlagsAttribute"/>.
    /// </summary>
    Enum,

    /// <summary>
    /// A parameter, which can have the caller information attributes.
    /// </summary>
    Parameter,
}
