namespace CSharpV.Cawd.Translation;

/// <summary>
/// Specifies the code of an unsupported feature, which never changes and refers the user to the help page of the feature.
/// </summary>
public enum UnsupportedCode
{
    /// <summary>
    /// No unsupported feature: the empty value of <c>Unsupported</c>.
    /// </summary>
    None = 0,

    /// <summary>
    /// Not supported: a listed symbol, or a dependency, that is not a class, a record, an interface, an enum, a readonly structure or a delegate type, such as a method.
    /// </summary>
    UnsupportedSymbolKind = 1001,

    /// <summary>
    /// Not supported: a symbol with no source that is not in a compilation of the list, not declared in the CAWD framework, and not an external type or a declared member of one, such as a type of an assembly that the contract catalog doesn't know, or a .NET type that the framework doesn't declare.
    /// </summary>
    SymbolWithoutSource = 1002,

    /// <summary>
    /// Not supported: a modifier that is not listed as supported or ignored.
    /// </summary>
    UnsupportedModifier = 1003,

    /// <summary>
    /// Not supported: an attribute that the Attributes section doesn't list as ignored.
    /// </summary>
    UnsupportedAttribute = 1004,

    /// <summary>
    /// Not supported: two different identifiers with the same hash.
    /// </summary>
    HashCollision = 1005,

    /// <summary>
    /// Not supported: a method that overrides or implements several root methods.
    /// </summary>
    SeveralRootMethods = 1006,

    /// <summary>
    /// Not supported: the same generic class or interface in the bases with different type arguments.
    /// </summary>
    GenericBaseTwice = 1007,

    /// <summary>
    /// Not supported: two different inherited methods with the same signature.
    /// </summary>
    InheritedSignatureConflict = 1008,

    /// <summary>
    /// Not supported: a member that is not a method, a field, a constructor, a property or a nested type, such as a delegate declaration.
    /// </summary>
    UnsupportedMemberKind = 1009,

    /// <summary>
    /// Not supported: a partial method.
    /// </summary>
    PartialMethod = 1010,

    /// <summary>
    /// Not supported: a base class declared in the framework that the framework manifest doesn't list as derivable, or an external type used as a base class.
    /// </summary>
    FrameworkBaseClass = 1011,

    /// <summary>
    /// Not supported: a static member in an interface.
    /// </summary>
    InterfaceStaticMember = 1012,

    /// <summary>
    /// Not supported: a default interface method or accessor, including a <c>virtual</c> member of an interface.
    /// </summary>
    InterfaceMemberWithBody = 1013,

    /// <summary>
    /// Not supported: a structure or a record structure without <c>readonly</c>, or a value of a structure declared in the framework that is not readonly in .NET.
    /// </summary>
    MutableStructure = 1014,

    /// <summary>
    /// Not supported: a structure that implements an interface.
    /// </summary>
    StructureWithBases = 1015,

    /// <summary>
    /// Not supported: a record that derives from a record, or that is the base of a record.
    /// </summary>
    RecordInheritance = 1016,

    /// <summary>
    /// Not supported: an abstract record.
    /// </summary>
    AbstractRecord = 1017,

    /// <summary>
    /// Not supported: a record that declares its own copy constructor or equality operators, or an <c>Equals</c> method whose expression is not supported.
    /// </summary>
    RecordCustomEquality = 1018,

    /// <summary>
    /// Not supported: a record with a field whose type has no supported <c>==</c>.
    /// </summary>
    RecordFieldWithoutEquality = 1019,

    /// <summary>
    /// Not supported: top-level statements, and the <c>Program</c> class that C# generates for them.
    /// </summary>
    TopLevelStatements = 1020,

    /// <summary>
    /// Not supported: a union type, declared with <c>union</c>, and a union conversion.
    /// </summary>
    UnionType = 1021,

    /// <summary>
    /// Not supported: an explicit implementation of an interface method or property.
    /// </summary>
    ExplicitInterfaceImplementation = 2001,

    /// <summary>
    /// Not supported: a method with the signature of a base method that it doesn't override or implement.
    /// </summary>
    MethodHiding = 2002,

    /// <summary>
    /// Not supported: a method without body that is not abstract, such as an <c>extern</c> method.
    /// </summary>
    MethodWithoutBody = 2003,

    /// <summary>
    /// Not supported: an assignment of a <c>readonly</c> field outside the first phase of a constructor, or of a <c>readonly</c> static field outside the static constructor.
    /// </summary>
    ReadonlyFieldAssignment = 2004,

    /// <summary>
    /// Not supported: a field without default value that is not assigned in the first phase of a constructor.
    /// </summary>
    FieldNotInitialized = 2005,

    /// <summary>
    /// Not supported: a <c>readonly</c> field assigned more than once in the first phase.
    /// </summary>
    ReadonlyFieldAssignedTwice = 2006,

    /// <summary>
    /// Not supported: a static field without default value and without initializer.
    /// </summary>
    StaticFieldWithoutInitializer = 2007,

    /// <summary>
    /// Not supported: a static field or static auto-property in a generic class.
    /// </summary>
    StaticFieldInGenericType = 2008,

    /// <summary>
    /// Not supported: an indexer declared in a class of the compilation.
    /// </summary>
    IndexerDeclaration = 2009,

    /// <summary>
    /// Not supported: a property with accessors with and without body, such as with the <c>field</c> keyword in a <c>get</c> or <c>set</c> accessor.
    /// </summary>
    PropertyWithMixedAccessors = 2010,

    /// <summary>
    /// Not supported: an initializer on a property that is not an auto-property.
    /// </summary>
    PropertyInitializer = 2011,

    /// <summary>
    /// Not supported: an <c>init</c> accessor with a body that is not a supported normalization, or a <c>required</c> property whose accessors have a body.
    /// </summary>
    InitAccessorWithBody = 2012,

    /// <summary>
    /// Not supported: a <c>get</c> accessor that must be a pure getter and is not pure-eligible.
    /// </summary>
    PureGetterNotEligible = 2013,

    /// <summary>
    /// Not supported: a primary constructor parameter that is assigned or passed as <c>ref</c> or <c>out</c>.
    /// </summary>
    AssignedPrimaryConstructorParameter = 2014,

    /// <summary>
    /// Not supported: a parameter modifier that is not supported, such as <c>scoped</c>, <c>params</c> on a type that is not an array, or a modifier on a primary constructor or lambda parameter.
    /// </summary>
    UnsupportedParameterModifier = 2015,

    /// <summary>
    /// Not supported: an assignment of a parameter that is neither <c>ref</c> nor <c>out</c>.
    /// </summary>
    ParameterAssignment = 2016,

    /// <summary>
    /// Not supported: a local function that uses a variable it cannot capture, or assigns a captured variable.
    /// </summary>
    LocalFunctionCapture = 2017,

    /// <summary>
    /// Not supported: a method or a local function used as a delegate.
    /// </summary>
    MethodGroupConversion = 2018,

    /// <summary>
    /// Not supported: a user-defined operator or conversion, declared or used, other than an operator of a framework type that the framework declares as a framework function.
    /// </summary>
    UserDefinedOperator = 2019,

    /// <summary>
    /// Not supported: an event, declared or used.
    /// </summary>
    EventDeclaration = 2020,

    /// <summary>
    /// Not supported: a finalizer.
    /// </summary>
    Finalizer = 2021,

    /// <summary>
    /// Not supported: a <c>ref</c> return, a <c>ref</c> local, or a <c>ref</c> iteration variable.
    /// </summary>
    RefReturnOrLocal = 2022,

    /// <summary>
    /// Not supported: an extension operator, an extension member that is <c>virtual</c>, <c>abstract</c> or <c>override</c>, or an extension block with a <c>ref</c>, <c>in</c>, <c>ref readonly</c> or <c>scoped</c> receiver.
    /// </summary>
    UnsupportedExtensionMember = 2023,

    /// <summary>
    /// Not supported: a type that is not listed, such as <c>object</c> or <c>dynamic</c>.
    /// </summary>
    UnsupportedType = 3001,

    /// <summary>
    /// Not supported: an operation on <c>float</c> or <c>double</c> that the floating-point model doesn't support, such as <c>%</c>, or an operator on
    /// <c>float?</c> or <c>double?</c>.
    /// </summary>
    FloatingPoint = 3002,

    /// <summary>
    /// Not supported: an operation on <c>decimal</c> that the model doesn't support, such as <c>%</c>, or a cast between <c>decimal</c> and <c>float</c>,
    /// <c>double</c> or an enum.
    /// </summary>
    DecimalType = 3003,

    /// <summary>
    /// Not supported: a pointer or a function pointer.
    /// </summary>
    PointerType = 3004,

    /// <summary>
    /// Not supported: a type parameter with the <c>?</c> annotation.
    /// </summary>
    NullableTypeParameter = 3005,

    /// <summary>
    /// Not supported: a conversion between types that differ only in the nullable annotations of their type arguments or elements.
    /// </summary>
    NullableAnnotationConversion = 3006,

    /// <summary>
    /// Not supported: a conversion that relies on variance, including array covariance.
    /// </summary>
    VarianceConversion = 3007,

    /// <summary>
    /// Not supported: a conversion of <c>string</c> to another type, or <c>string</c> as the type argument of a type parameter with the <c>class</c> constraint.
    /// </summary>
    StringConversion = 3008,

    /// <summary>
    /// Not supported: a conversion of an array to <c>System.Array</c>, <c>object</c> or an interface.
    /// </summary>
    ArrayConversion = 3009,

    /// <summary>
    /// Not supported: a conversion of a structure to <c>object</c> or to an interface.
    /// </summary>
    StructureBoxing = 3010,

    /// <summary>
    /// Not supported: a multidimensional array.
    /// </summary>
    MultidimensionalArray = 3011,

    /// <summary>
    /// Not supported: a member of an array other than <c>Length</c>, such as <c>LongLength</c>, <c>Rank</c> or <c>Clone()</c>.
    /// </summary>
    UnsupportedArrayMember = 3012,

    /// <summary>
    /// Not supported: <c>new T[n]</c> with a type parameter <c>T</c>.
    /// </summary>
    TypeParameterArrayCreation = 3013,

    /// <summary>
    /// Not supported: a tuple with fewer than 2 or more than 7 elements.
    /// </summary>
    TupleArity = 3014,

    /// <summary>
    /// Not supported: an assignment of an element of a tuple.
    /// </summary>
    TupleElementAssignment = 3015,

    /// <summary>
    /// Not supported: a constraint that is not supported, such as <c>struct</c>, <c>unmanaged</c>, <c>new()</c> or a type parameter, or a constraint on a structure.
    /// </summary>
    UnsupportedConstraint = 3016,

    /// <summary>
    /// Not supported: a class or interface constraint that has bases.
    /// </summary>
    ConstraintWithBases = 3017,

    /// <summary>
    /// Not supported: a <c>Func</c> type that can be <c>null</c>.
    /// </summary>
    NullableFunction = 3018,

    /// <summary>
    /// Not supported: a delegate type that is not a <c>Func</c> type and is not declared in the framework or in the compilation, a declared delegate type with a
    /// variant type parameter, a ref, out or in parameter, or a result returned by reference, and an expression tree.
    /// </summary>
    UnsupportedDelegateType = 3019,

    /// <summary>
    /// Not supported: the default value of a structure that has a field without default value.
    /// </summary>
    StructureWithoutDefault = 3020,

    /// <summary>
    /// Not supported: a member of <c>mpq_t</c> or <c>mpz_t</c> of MpfrDotNet that the CAWD framework doesn't declare, such as a member that modifies an instance,
    /// <c>ToString</c>, or <c>/</c> and <c>%</c> on <c>mpz_t</c>, or a constructor from a string that is not a constant or that is not supported.
    /// </summary>
    RationalMember = 3021,

    /// <summary>
    /// Not supported: a version of an external assembly, such as MpfrDotNet, that the CAWD framework doesn't list, for which its declarations are not valid.
    /// </summary>
    ExternalAssemblyVersion = 3022,

    /// <summary>
    /// Not supported: a statement that is not listed, such as <c>goto</c>, a labeled statement, a <c>checked</c> or <c>unchecked</c> block, <c>unsafe</c> or <c>fixed</c>.
    /// </summary>
    UnsupportedStatement = 4001,

    /// <summary>
    /// Not supported: <c>goto case</c> or <c>goto default</c>.
    /// </summary>
    GotoCase = 4002,

    /// <summary>
    /// Not supported: <c>continue</c> in a <c>for</c> loop.
    /// </summary>
    ContinueInFor = 4003,

    /// <summary>
    /// Not supported: <c>continue</c> in a loop whose condition contains a hoisted call.
    /// </summary>
    ContinueWithHoistedCondition = 4004,

    /// <summary>
    /// Not supported: a <c>break</c> or <c>continue</c> that leaves a <c>try</c> statement that has a <c>finally</c> block.
    /// </summary>
    JumpOutOfFinally = 4005,

    /// <summary>
    /// Not supported: an exception filter that calls a method that can throw, or that contains a throw expression.
    /// </summary>
    ExceptionFilter = 4006,

    /// <summary>
    /// Not supported: a <c>foreach</c> over a collection that is not an array, a framework collection or a LINQ chain, such as <c>IEnumerable&lt;T&gt;</c>.
    /// </summary>
    UnsupportedCollection = 4007,

    /// <summary>
    /// Not supported: a <c>foreach</c> whose iteration variable needs an explicit conversion.
    /// </summary>
    ForeachExplicitConversion = 4008,

    /// <summary>
    /// Obsolete since 1.0, in which local <c>const</c> declarations are supported.
    /// </summary>
    LocalConstant = 4009,

    /// <summary>
    /// Not supported: a <c>switch</c> section with several labels that declares pattern variables.
    /// </summary>
    SwitchSectionVariables = 4010,

    /// <summary>
    /// Not supported: a <c>using</c> resource that is not a class or interface implementing <c>IDisposable</c>, or <c>IAsyncDisposable</c> for <c>await using</c>.
    /// </summary>
    UnsupportedResource = 4011,

    /// <summary>
    /// Not supported: a <c>lock</c> on an expression that is not a class, an interface or <c>System.Threading.Lock</c>.
    /// </summary>
    UnsupportedLockType = 4012,

    /// <summary>
    /// Not supported: an assignment target that is not supported, such as a field of a type parameter receiver.
    /// </summary>
    UnsupportedAssignmentTarget = 4013,

    /// <summary>
    /// Not supported: a <c>ref</c> or <c>out</c> argument that is not a local variable, a <c>ref</c> or <c>out</c> parameter, a declaration or a discard.
    /// </summary>
    RefArgumentTarget = 4014,

    /// <summary>
    /// Not supported: the same variable passed twice as <c>ref</c> or <c>out</c> in a call.
    /// </summary>
    DuplicateRefArgument = 4015,

    /// <summary>
    /// Not supported: a <c>ref</c> or <c>out</c> argument of a method that can throw, in a <c>try</c> block, declared outside that block.
    /// </summary>
    RefArgumentInTry = 4016,

    /// <summary>
    /// Not supported: an <c>in</c> or <c>ref readonly</c> argument that is a field that is not <c>readonly</c>, or an array element.
    /// </summary>
    InArgumentAliasing = 4017,

    /// <summary>
    /// Not supported: a method that uses <c>yield</c>.
    /// </summary>
    Iterator = 4018,

    /// <summary>
    /// Not supported: the condition of a <c>Debug.Assert</c> call that contains a call, a creation, a pattern variable or a throw expression.
    /// </summary>
    AssertionNeedsHoisting = 4019,

    /// <summary>
    /// Not supported: a throw helper of an argument exception that is not listed, used other than as an expression statement, or with arguments of a type that is not supported.
    /// </summary>
    UnsupportedArgumentGuard = 4020,

    /// <summary>
    /// Not supported: an expression that is not listed, such as a query expression or <c>sizeof</c>.
    /// </summary>
    UnsupportedExpression = 5001,

    /// <summary>
    /// Not supported: an assignment, an increment or a decrement used as a value.
    /// </summary>
    AssignmentAsValue = 5002,

    /// <summary>
    /// Not supported: <c>/</c> or <c>%</c> on a signed integer type.
    /// </summary>
    SignedDivision = 5003,

    /// <summary>
    /// Not supported: a bitwise operator on an enum without the <c>Flags</c> attribute.
    /// </summary>
    BitwiseOperator = 5004,

    /// <summary>
    /// Not supported: a cast that is not between integer types, <c>char</c>, enums, or from a nullable value type.
    /// </summary>
    UnsupportedCast = 5005,

    /// <summary>
    /// Obsolete since 1.0, in which <c>checked</c> and <c>unchecked</c> expressions that are not constant are supported.
    /// </summary>
    CheckedExpression = 5006,

    /// <summary>
    /// Not supported: an interpolated string with a hole that is not a <c>string</c>, with an alignment or a format, or converted to another type than <c>string</c>.
    /// </summary>
    InterpolatedString = 5007,

    /// <summary>
    /// Not supported: the <c>as</c> operator with a type that is not a class or an interface, or between types that are not related.
    /// </summary>
    AsOperator = 5008,

    /// <summary>
    /// Not supported: the <c>??=</c> operator.
    /// </summary>
    NullCoalescingAssignment = 5009,

    /// <summary>
    /// Not supported: a <c>?.</c> or <c>?[]</c> operator used as the target of an assignment, or on a receiver whose type is not supported.
    /// </summary>
    NullConditional = 5010,

    /// <summary>
    /// Not supported: an operator, or an operand type of an operator, that is not listed, such as <c>+</c> with a <c>string</c> and an <c>int</c>.
    /// </summary>
    UnsupportedOperator = 5011,

    /// <summary>
    /// Not supported: a comparison with <c>null</c> of a value whose type cannot be <c>null</c>.
    /// </summary>
    NullComparison = 5012,

    /// <summary>
    /// Not supported: <c>==</c> or <c>!=</c> on a type parameter without the <c>class</c> constraint.
    /// </summary>
    TypeParameterEquality = 5013,

    /// <summary>
    /// Not supported: an element access other than on an array or through a framework function.
    /// </summary>
    UnsupportedElementAccess = 5014,

    /// <summary>
    /// Not supported: a range or an index from the end on a type other than an array or a <c>string</c>, or a value of type <c>System.Index</c> or <c>System.Range</c>.
    /// </summary>
    RangeOrIndexFromEnd = 5015,

    /// <summary>
    /// Not supported: a spread element <c>..</c> whose source is not an array, a framework collection or a LINQ chain.
    /// </summary>
    SpreadElement = 5016,

    /// <summary>
    /// Not supported: a nested initializer or an index initializer.
    /// </summary>
    NestedInitializer = 5017,

    /// <summary>
    /// Not supported: a call in the value of an <c>init</c> or <c>required</c> member in an object initializer.
    /// </summary>
    InitializerValueWithCall = 5018,

    /// <summary>
    /// Not supported: a collection expression whose type is not an array or a class with <c>Add</c>, or with a <c>with</c> element.
    /// </summary>
    UnsupportedCollectionExpression = 5019,

    /// <summary>
    /// Not supported: a throw expression in a lambda, a <c>switch</c> expression arm that cannot be hoisted, or a contract.
    /// </summary>
    ThrowExpressionPosition = 5020,

    /// <summary>
    /// Not supported: a lambda that reads mutable state, calls a method, creates an object, assigns, or captures a variable that is assigned.
    /// </summary>
    LambdaWithState = 5021,

    /// <summary>
    /// Not supported: a comparison of a <c>Func</c> value with <c>null</c> or with another <c>Func</c> value, or of two values of another delegate type, including as elements of tuples or of collections.
    /// </summary>
    FunctionComparison = 5022,

    /// <summary>
    /// Not supported: a list pattern.
    /// </summary>
    ListPattern = 5023,

    /// <summary>
    /// Not supported: a pattern that is not listed, or a type pattern on a type that is not supported.
    /// </summary>
    UnsupportedPattern = 5024,

    /// <summary>
    /// Not supported: <c>&amp;</c> or <c>|</c> on <c>bool?</c>.
    /// </summary>
    LiftedBooleanLogic = 5025,

    /// <summary>
    /// Not supported: a deconstruction that calls a <c>Deconstruct</c> method.
    /// </summary>
    UnsupportedDeconstruction = 5026,

    /// <summary>
    /// Not supported: a call of a member generated for a record and not translated, such as <c>ToString()</c>.
    /// </summary>
    RecordGeneratedMemberCall = 5027,

    /// <summary>
    /// Not supported: a member accessed on a type parameter value through a type that is not one of its bounds.
    /// </summary>
    TypeParameterReceiver = 5028,

    /// <summary>
    /// Not supported: <c>??</c> with a left operand of a type that is not supported.
    /// </summary>
    NullCoalescingOperand = 5029,

    /// <summary>
    /// Not supported: a LINQ method or overload that is not listed, a chain that is not consumed in the expression where it is written, a source that is not an array, a framework collection, a chain or a sequence parameter, a sequence parameter used other than as a source, or the argument of a sequence parameter that reads mutable state.
    /// </summary>
    UnsupportedLinqCall = 5030,

    /// <summary>
    /// Not supported: a lambda converted to a closure type whose body can throw, or a method group converted to a closure type whose method can throw.
    /// </summary>
    ThrowingClosure = 5031,

    /// <summary>
    /// Not supported: a local variable that a closure captures and that is assigned, and that has no initializer, is passed as an <c>out</c> or <c>ref</c> argument, or is not declared by a local declaration statement, or a closure that declares or calls a local function.
    /// </summary>
    UnsupportedCapture = 5032,

    /// <summary>
    /// Not supported: a contract tag that is malformed, on a member that doesn't support it, with an <c>accessor</c> attribute that is not valid, or whose condition is not valid, or an <c>&lt;invariant&gt;</c> tag that the analyzer reports.
    /// </summary>
    InvalidContractTag = 6001,

    /// <summary>
    /// Not supported: a condition of a contract that contains a call, a creation or a pattern variable.
    /// </summary>
    ConditionNeedsHoisting = 6002,

    /// <summary>
    /// Not supported: a task type other than a return type or the type of a task variable, a task expression that is not awaited, returned or stored in a task variable, an <c>async</c> method that returns <c>void</c>, an <c>async</c> lambda, <c>await foreach</c> and asynchronous iterators.
    /// </summary>
    AsynchronousCode = 6003,

    /// <summary>
    /// Not supported: a <c>volatile</c> field or a method of <c>System.Threading.Interlocked</c>.
    /// </summary>
    SharedState = 6004,

    /// <summary>
    /// Not supported: a precondition that uses <c>this</c> on an <c>init</c> accessor, or on a <c>set</c> accessor bypassed by an assignment of the backing field.
    /// </summary>
    BypassedAccessorPreconditionWithThis = 6005,

    /// <summary>
    /// Not supported: an invariant whose condition reads the mutable state of another value, such as the number of elements of a list.
    /// </summary>
    InvariantReadsMutableState = 6006,

    /// <summary>
    /// Not supported: a class with immutable invariants used as a bound of a type parameter.
    /// </summary>
    InvariantTypeAsBound = 6007,

    /// <summary>
    /// Not supported: a member named by <c>MemberNotNull</c> or <c>MemberNotNullWhen</c> that is not a field or a property whose <c>get</c> accessor is a pure getter.
    /// </summary>
    UnsupportedNotNullMember = 6008,

    /// <summary>
    /// Not supported: an old value in a postcondition of a constructor whose operand reads mutable state or uses <c>this</c>.
    /// </summary>
    OldValueInConstructor = 6009,

    /// <summary>
    /// Not supported: an <c>&lt;unverified&gt;</c> tag on a field, a constructor, an operator, a conversion or an event of a type that is not unverified, or on a member of a type that has invariants.
    /// </summary>
    UnsupportedUnverifiedMember = 6010,

    /// <summary>
    /// Not supported: a call of <c>Loop.Invariant</c> or <c>Loop.Decreases</c> that is not among the first statements of the body of a <see langword="while"/>, <see langword="for"/> or <see langword="foreach"/> statement or the last statements of the body of a <see langword="do"/> statement, or in a body that is not a block.
    /// </summary>
    MisplacedLoopInvariant = 6011,

    /// <summary>
    /// Not supported: a read of <c>Position</c> outside the condition of an invariant call of a loop.
    /// </summary>
    MisplacedLoopPosition = 6012,

    /// <summary>
    /// Not supported: a read of <c>Position</c> on an expression that is not a name chain, or that matches the collection of no enclosing <see langword="foreach"/> statement.
    /// </summary>
    UnsupportedLoopPositionReceiver = 6013,

    /// <summary>
    /// Not supported: a loop invariant, or a value of <c>Loop.Decreases</c>, that uses a local variable that is not in scope at the head of the loop, such as the iteration variable of the <see langword="foreach"/> statement.
    /// </summary>
    LoopInvariantOutOfScope = 6014,

    /// <summary>
    /// Not supported: an assignment, in code that is not translated, of the state read by an invariant over mutable state.
    /// </summary>
    UncheckedInvariantWrite = 6015,

    /// <summary>
    /// Not supported: a second call of <c>Loop.Decreases</c> in the same loop, a call in a <see langword="foreach"/> statement, a call with an array as its second argument, or a value whose type is not an integer type.
    /// </summary>
    UnsupportedLoopTermination = 6016,

    /// <summary>
    /// Not supported: a contract helper that is not translated, or that is used in a way that has no translation.
    /// </summary>
    UnsupportedHelper = 6017,
}
