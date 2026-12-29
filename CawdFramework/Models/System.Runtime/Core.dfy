// The declarations with a fixed name that the translated code uses for exceptions, nullable value types, arrays, collections, asynchronous code and closures.

// The result of a method that can throw (see the Outcome Type section of the translation library specification). The exception is the trait of System.Exception.
datatype Outcome<T> = Normal(value: T) | Thrown(exception: t_505f6dde21d68468)

// A nullable value type (see the Nullable Value Types section).
datatype Nullable<T> = NoValue | HasValue(Value: T)

// The length of an array, which arrays created by the translated code always have in the range of int32 (see the Array Length section).
function {:axiom} ArrayLength<T>(a: array<T>): int32
    ensures ArrayLength(a) as int == a.Length

// The elements of an array given to a sequence parameter, with the bound on their number (see the Sequence Parameters section).
function ArrayElements<T>(a: array<T>): (result: BoundedSeq<T>)
    reads a
    ensures result == a[..]
{
    var length := ArrayLength(a);
    a[..]
}

// The sequence of the elements of a .NET collection, which cannot have 2^31 elements or more. A derivable collection, and System.String, guarantee this
// bound with this type rather than with a postcondition (see the Derivable Classes section of the framework specification).
type BoundedSeq<T> = s: seq<T> | |s| < 0x8000_0000 witness []

// A point where other code can run, at an await that is not a call, and after the creation of a task variable (see the Asynchronous Code section).
// Its frame allows the modification of any object, so that Dafny forgets what it knew about their fields.
method Interleave()
    modifies (iset o: object {:nowarn} | true)
{
}

// A local variable that a closure captures and that is assigned, shared by the member and its closures (see the Lambdas section).
class Cell<T>
{
    var Value: T

    constructor(value: T)
        ensures Value == value
    {
        Value := value;
    }
}
