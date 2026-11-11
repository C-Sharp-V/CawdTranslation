// The declarations with a fixed name that the translated code uses for typeof expressions (see the typeof Expressions section of the translation library
// specification). The result is the trait of System.Type, whose declaration is generated.

// The type of a C# type whose translation is not shared with another C# type, given as its translation. A call with the same type argument always gives the
// same object, including through a type parameter.
function {:axiom} TypeOf<T>(): t_dd9cbfa435ce2cf2

// The type of a closed C# type that has no translation, or whose translation is shared with another C# type, such as nint with long, given as its
// documentation comment ID. Two different IDs give two different objects, since TypeIdOf recovers the ID.
function {:axiom} TypeOfId(id: string): t_dd9cbfa435ce2cf2
    ensures TypeIdOf(TypeOfId(id)) == id

// The documentation comment ID of a type obtained with TypeOfId.
function {:axiom} TypeIdOf(t: t_dd9cbfa435ce2cf2): string
