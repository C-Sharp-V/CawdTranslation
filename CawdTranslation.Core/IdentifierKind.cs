namespace CSharpV.Cawd.Translation.Core;

/// <summary>
/// Specifies the kind of a Dafny name, which gives the prefix of its hash.
/// </summary>
internal enum IdentifierKind
{
    /// <summary>
    /// The Dafny class of a class, with the <c>c_</c> prefix.
    /// </summary>
    Class,

    /// <summary>
    /// An interface, with the <c>i_</c> prefix.
    /// </summary>
    Interface,

    /// <summary>
    /// A method, named after the signature of its root method, with the <c>m_</c> prefix.
    /// </summary>
    Method,

    /// <summary>
    /// The implementation method of a virtual or overriding method, with the <c>b_</c> prefix.
    /// </summary>
    ImplementationMethod,

    /// <summary>
    /// A field, including the backing field of an auto-property, with the <c>f_</c> prefix.
    /// </summary>
    Field,

    /// <summary>
    /// The body method of a constructor, with the <c>k_</c> prefix.
    /// </summary>
    ConstructorBody,

    /// <summary>
    /// A Dafny constructor, with the <c>n_</c> prefix.
    /// </summary>
    Constructor,

    /// <summary>
    /// A parameter, with the <c>p_</c> prefix.
    /// </summary>
    Parameter,

    /// <summary>
    /// A local variable, with the <c>v_</c> prefix.
    /// </summary>
    Variable,

    /// <summary>
    /// A type parameter, with the <c>g_</c> prefix.
    /// </summary>
    TypeParameter,

    /// <summary>
    /// The trait of a class, with the <c>t_</c> prefix, not stored in the table of identifiers.
    /// </summary>
    Trait,

    /// <summary>
    /// The trait of the static state of a class, with the <c>z_</c> prefix, not stored in the table of identifiers.
    /// </summary>
    StaticStateTrait,

    /// <summary>
    /// The function that returns the static state of a class, with the <c>s_</c> prefix, not stored in the table of identifiers.
    /// </summary>
    StaticStateFunction,

    /// <summary>
    /// The static initializer method of a class, with the <c>a_</c> prefix, not stored in the table of identifiers.
    /// </summary>
    StaticInitializer,

    /// <summary>
    /// The incoming value of a <see langword="ref"/> parameter, with the <c>o_</c> prefix.
    /// </summary>
    IncomingValue,

    /// <summary>
    /// An enum, with the <c>u_</c> prefix.
    /// </summary>
    Enum,

    /// <summary>
    /// The datatype of a structure, with the <c>x_</c> prefix.
    /// </summary>
    Datatype,

    /// <summary>
    /// The constructor of the datatype of a structure, with the <c>y_</c> prefix.
    /// </summary>
    DatatypeConstructor,

    /// <summary>
    /// The subset type of the values of a type with invariants, with the <c>e_</c> prefix.
    /// </summary>
    InvariantSubset,

    /// <summary>
    /// The subset type of the values of a class with invariants that can be <see langword="null"/>, with the <c>d_</c> prefix.
    /// </summary>
    NullableInvariantSubset,

    /// <summary>
    /// The conversion function of a type with invariants, with the <c>l_</c> prefix.
    /// </summary>
    InvariantConversion,

    /// <summary>
    /// The class of a closure, with the <c>r_</c> prefix.
    /// </summary>
    Closure,

    /// <summary>
    /// The axiom of a class with invariants over mutable state, with the <c>j_</c> prefix.
    /// </summary>
    InvariantAxiom,

    /// <summary>
    /// The ghost variable that holds the unchecked instances of a class with invariants over mutable state, with the <c>q_</c> prefix.
    /// </summary>
    UncheckedInstances,
}
