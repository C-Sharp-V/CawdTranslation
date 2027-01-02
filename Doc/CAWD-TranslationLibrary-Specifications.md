# Contract Analysis With Dafny - Translation - Specifications

This is the specification document for the translation library that is part of the Contract Analysis With Dafny (CAWD) toolchain.

## Summary

This section is informative only. It provides some context.

The Dafny language supports features related to code verification that C# lacks: preconditions and postconditions, static analysis of the execution flow, detection of infinite recursions, and so on. Rather than trying to add support for them using a dedicated system, the CAWD toolchain converts C# source to its Dafny equivalent, then verifies the code, and finally converts Dafny errors back to C#.

A key element of the toolchain is the translation from C# to Dafny. While it may not be always possible to convert them faithfully, if a sufficiently large subset of C# features has an equivalent in Dafny then verifying C# source code becomes possible, albeit with limitations.

The purpose of this library is to perform the translation from C# to Dafny as faithfully as possible.

This is a proof of concept. Not all C# code can be translated, and in fact initially it's rather the opposite: only a very limited subset is supported.

## Architecture

The translation library is a .NET library targeting .NET 10.

The library supports Roslyn version 5.12, and converts to Dafny version 4.11.

The library provides the following classes:
+ `TranslatorFactory`: this class is used to create instances of `Translator`.
+ `Translator`: this class performs the translation from a C# compilation to Dafny source text.
+ `TranslatorOptions`: this class holds the options of a translation.

All classes are grouped in the `CSharpV.Cawd.Translation` namespace.

The library is made of five assemblies, released together in one package. Each assembly refers only to those above it in this list:
+ `CSharpV.Cawd.Translation.Core`: names, Dafny text, the framework manifest and unsupported features.
+ `CSharpV.Cawd.Translation.Analysis`: questions about C# code, whose answers are not Dafny text.
+ `CSharpV.Cawd.Translation.Expressions`: the translation of types and expressions.
+ `CSharpV.Cawd.Translation.Statements`: the translation of statements, assignments and lambdas.
+ `CSharpV.Cawd.Translation`, the main assembly: the translation of type declarations and their members, and the entry points of the library, `TranslatorFactory` and `Translator`.

A client uses the main assembly. The public types that the other assemblies need, such as `TranslatorOptions` and `Unsupported`, are declared in `CSharpV.Cawd.Translation.Core`, in the `CSharpV.Cawd.Translation` namespace, and the main assembly forwards them. The other assemblies have no public type, and the namespace of an internal type is the name of its assembly.

### CAWD Framework

The translated code relies on the CAWD framework, a set of one or more Dafny libraries specified in the [CAWD Framework specification](CAWD-Framework-Specifications.md) and built by the `CawdFramework` project of this solution. The framework comes along with the translation library, and both are released together at the same version, so that the framework always follows the rules of this specification, in particular the [Identifiers](#identifiers) section. The framework declares:
+ The Dafny types that represent C# types with no direct equivalent in Dafny, such as `int32`, `uint64` and `char16` (see the [Types](#types) section).
+ Classes and interfaces that have no source in the translated compilation, such as `System.Threading.Mutex`, `System.String` and `System.Threading.Monitor`, with the types they depend on. Collection classes, such as `List<T>`, declare an `Elements` function (see the [Foreach Statement](#foreach-statement) section).
+ The `StringLiteral` function, which gives the string of a literal (see the [Strings](#strings) section), the `ArrayLength` function, which gives the length of an array (see the [Arrays](#arrays) section), and the `TypeOf`, `TypeOfId` and `TypeIdOf` functions, which give the `System.Type` of a type (see the [Typeof Expression](#typeof-expression) section).
+ `System.Exception` and the exception classes that derive from it, and the `Outcome` datatype, which represents the result of a method that can throw (see the [Exceptions](#exceptions) section).
+ The `Nullable` datatype, which represents nullable value types (see the [Nullable Value Types](#nullable-value-types) section).

The translation library knows what the framework declares from two sources, which are released together with the framework, in the versions it was built from: the framework manifest, and the contract catalog (`CSharpV.Contracts.Catalog`). Their content and format, and the way the framework is built from them, are specified in the [CAWD Framework specification](CAWD-Framework-Specifications.md).

The framework manifest lists:
+ The classes and interfaces declared in the framework, by documentation comment ID, each with the base class and the interfaces that the framework declares for it, which can be fewer than in .NET.
+ For each assembly whose methods the framework declares, the assembly version whose contracts were used to build the framework.
+ The methods, including accessors, that the framework declares as Dafny functions rather than methods, the framework functions (see the [Framework Function Call](#framework-function-call) section), and among them those that read no mutable state, which lambdas can call (see the [Lambda Expression](#lambda-expression) section), and those that have no body, which a class derived from a derivable class redeclares (see the [Exception Classes](#exception-classes) section).
+ The `requires` and `ensures` clauses of the methods and functions without body, and of the constructors, of the derivable classes, which a class derived from them redeclares with these clauses (see the [Exception Classes](#exception-classes) section).
+ The classes and structures that are collections (see the [Foreach Statement](#foreach-statement) section), and among them those whose `Elements` function reads no mutable state (see the [Lambda Expression](#lambda-expression) section).
+ The classes that a class of the compilation can derive from, the derivable classes, which include all the exception classes (see the [Exception Classes](#exception-classes) section).
+ The readonly structures that have a default value (see the [Structure Constructors](#structure-constructors) section).
+ The methods excluded from the framework: the public methods, constructors and accessors of the declared types that the framework doesn't declare, because their declaration cannot be translated, or because their type is declared in a Dafny model that doesn't declare them (see below).
+ The names of the .NET assemblies of the reference pack from which the framework was built, whose types are never external types when the framework builder generates the declarations of the framework (see the [Referenced Assemblies](#referenced-assemblies) section).
+ The external assemblies of the framework, which are not .NET assemblies but contain declared types, such as `MpfrDotNet`, each with the versions of the assembly that the declarations of its types are valid for (see the External Assemblies section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). A use of the types of an external assembly is not supported if the compilation references a version that is not listed (see the [Exact Rationals](#exact-rationals) section).

A class or an interface is declared in the framework if its documentation comment ID is in the framework manifest. An accessor of a public property of such a class or interface, other than an indexer, is declared in the framework unless the manifest excludes it, whether the contract catalog has a contract for the property or not, so that the properties of the declared types can be used (see the [Throwing Methods](#throwing-methods) section). The `get` accessor of an indexer is declared in the framework only if it is a framework function, and the `set` accessor of an indexer of a collection is declared unless the manifest excludes it, as the accessors of a property. Another public method or constructor of such a class or interface, declared by the type itself, is declared in the framework if it is a framework function, and otherwise unless the manifest excludes it, whether the contract catalog has a contract for it or not: the catalog only has an entry for the methods whose documentation states a condition or an exception.

The contract catalog is queried, to decide whether a declared method can throw (see the [Throwing Methods](#throwing-methods) section), with the name of the assembly of its type in the manifest, the assembly version given by the manifest for that assembly, and the documentation comment ID of the method without its `M:` prefix. The assembly that contains the type in the translated compilation, and the version it references, are not used, so that the translation library and the framework always agree on the Dafny signatures of the declared methods: a compilation for netstandard2.0 finds most .NET types in the `netstandard` assembly, while the framework is built from the assemblies of .NET, such as `System.Collections` for `List<T>`.

The fields of a class or a structure declared in the framework are not declared in the framework, instance or static, except their `const` fields, whose uses are constants (see the [Constants](#constants) section), `string.Empty`, which is translated as a constant (see the [Strings](#strings) section), and the static readonly fields that the manifest lists with the framework functions, such as `TimeSpan.Zero`, whose read is translated as a call of their function, without arguments (see the [Framework Function Call](#framework-function-call) section). An access to another field of such a type is not supported (see the [Unsupported Feature Codes](#unsupported-feature-codes) section, `SymbolWithoutSource`). Protected members of a type declared in the framework are not declared either: they can only be used by a derived class, and a class of the compilation can derive from a class declared in the framework only if it is derivable (see the [Exception Classes](#exception-classes) section). A use or an override of a protected member of a framework class is not supported (`SymbolWithoutSource`).

A method of a class declared in the framework that is not declared in the framework is not supported (see the [Unsupported Feature Codes](#unsupported-feature-codes) section, `SymbolWithoutSource`). The contract of a declared method, as given by the catalog, decides whether the method can throw (see the [Throwing Methods](#throwing-methods) section), and gives the `requires` and `ensures` clauses of its declaration, as specified in the Contract Clauses section of the [CAWD Framework specification](CAWD-Framework-Specifications.md).

The following is informative. The documentation of a property is written under its `P:` member, and not under its accessors: the contract catalog has no entry for accessors, and gives the contract of each accessor in the entry of its property, a `PropertyContract` object whose key is the documentation comment ID of the property without its `P:` prefix. The key of a method in the contract catalog is the documentation comment ID of the method, without its `M:` prefix, which is also the string from which the [Identifiers](#identifiers) section computes its hash. The hash is computed from the Roslyn symbol of the translated compilation, so it always matches the name of the declaration in the framework, without any information from the catalog.

The framework builder generates the declarations of the framework with services of the translation library that are not part of its public API, made visible to the builder only with the `InternalsVisibleTo` attribute: the names, the translation of types, and the rule that decides whether a method can throw, applied to symbols of reference assemblies. They follow the rules of this specification, so that the declarations and the translated code agree. The names and signatures of these services are left to the implementation, since the builder and the translation library are released together.

The rules of this specification that depend on the framework, which are the rules on the declared types and methods above, the computation of root methods (see the [Identifiers](#identifiers) section), and the rule that decides whether a framework method can throw (see the [Throwing Methods](#throwing-methods) section), take as input a framework description: an object that holds the content of a framework manifest, that is the declared types with their base class and interfaces, the framework functions, the collections, the excluded methods, the .NET assemblies, and the contract version of each assembly. The translation library creates it from the framework manifest. The framework builder creates it from its manifest source and from the contract versions it selects, since the framework manifest doesn't exist yet when the builder runs. Both use the same rules, implemented once, in the translation library.

A service that cannot translate what it is given, for example a method whose parameter type is not supported, doesn't throw: it returns an `Unsupported` object, with the code of the unsupported feature (see the [Unsupported Class](#unsupported-class) section), which the builder uses to exclude the method and report a warning.

The framework is embedded in the translation library, as two resources produced by the framework builder: the Dafny library `CawdFramework.doo`, and the framework manifest `CawdFramework.json`. The client obtains the library with the [OpenFrameworkLibrary](#openframeworklibrary-method) method, writes it where it wants, and gives its path to Dafny with the `--library` option, together with the files in `DafnyFiles`. Dafny then uses its declarations, but doesn't verify them.

The client also gives Dafny the `--type-system-refresh` option, which type parameter bounds require (see the [Type Parameters](#type-parameters) section). It is described in section 8.20.3 of the Dafny reference manual.

### Referenced Assemblies

A compilation uses the types of the assemblies it references: the other projects of a solution, packages, and .NET. In the compilation, these types and their members are metadata symbols, which have no source. The [Translate](#translate-method) method takes a list of compilations, and resolves a symbol with no source in the following order:
1. **Another compilation of the list.** If the assembly that contains the symbol has the name and the version of the assembly of a compilation of the list, compared on `IAssemblySymbol.Identity` and `Compilation.Assembly.Identity`, the names case-insensitively, the symbol is replaced by the symbol of that compilation that has the documentation comment ID of its original definition, constructed with the same type arguments if the symbol is a constructed type or method. That symbol has a source, and is translated with the rules of this specification. If that compilation has no symbol with this documentation comment ID, the symbol is not supported, and the following steps don't apply. They don't apply either if the assembly that contains the symbol has the name of the assembly of a compilation of the list, but another version: the symbol is not supported, since the referencing compilation was built against another version of that code.
2. **The CAWD framework.** The symbol is declared in the framework, as specified in the [CAWD Framework](#cawd-framework) section. As there, a type is found by its documentation comment ID, whatever the assembly that contains it, such as `System.HashCode` in the `Microsoft.Bcl.HashCode` assembly on netstandard2.0.
3. **An external type.** The symbol is a type of an external assembly, or a member of such a type, which gets declarations generated from its metadata and from the contract catalog, as specified below.
4. Otherwise, the symbol is not supported (see the [Unsupported Feature Codes](#unsupported-feature-codes) section, `SymbolWithoutSource`).

A compilation can also reference another compilation of the list as a compilation, rather than as an assembly, as a project of a solution references another project. Its symbols then have a source, but they can be copies that Roslyn makes for the referencing compilation when the two compilations don't share the same references, and these copies are not the symbols of the semantic model of the source. A symbol with a source whose assembly has the name of the assembly of a compilation of the list, but is not that assembly, is replaced by the symbol of that compilation as in step 1.

The names of the translation are computed from documentation comment IDs (see the [Identifiers](#identifiers) section), so a type and its members have the same Dafny names whether they are used from their own compilation, from another compilation of the list, or as an external type.

The following is informative:
+ The documentation comment ID of an extension member includes the name of the grouping type that C# generates for its extension block, such as `P:CSharpV.Models.DataModelExtensions.<G>$CB791A215BC8D292BF1C08B166984032.IsValid`. C# computes this name from the signature of the block, so the ID is the same in the metadata of the referencing compilation and in the source of the compilation that declares the member, and the member is found by step 1. It is then translated through its implementation method (see the [Extension Blocks](#extension-blocks) section). An extension member of an external assembly is resolved through its implementation method as well (see the [External Types](#external-types) section).
+ A version mismatch in step 1 means that the client gives the source of a version of an assembly while another compilation references another version, such as a package of the previous release. Without the rule above, the symbol could be resolved as an external type, if the contract catalog knows the assembly, and the code that the client gave would be silently replaced by trusted declarations.

#### External Assemblies

An external assembly is an assembly referenced by a compilation of the list, that is not the assembly of a compilation of the list, and that the contract catalog knows: `ContractCatalog.TryGetAssemblyVersionList` returns `true` for its name, and the list has a version that is not greater than the version of the assembly. The contract version of the external assembly is the highest such version, the rule that the framework builder uses for the assemblies of .NET.

A .NET assembly is an assembly whose name is in the `RuntimeAssemblies` of the framework manifest, the assemblies of the reference pack from which the framework was built, or is `netstandard` or `mscorlib`, compared case-insensitively. A .NET assembly can be an external assembly, so a .NET type that the framework doesn't declare is an external type if the catalog knows its assembly, with the support of an external type: no framework function, no collection, no Dafny model and no derivable class (see the [External Types](#external-types) section). The framework declares the .NET types for which it gives more than this, through its manifest source. The catalog names the .NET assemblies after their reference assemblies, such as `System.Collections`, and has versions of them that match the reference pack of the framework: a compilation that references an older version of .NET, or that finds the .NET types in the `netstandard` or `mscorlib` assembly, which the catalog doesn't know, has no external .NET types.

When the framework builder generates the declarations of the framework with the services of the translation library, a .NET assembly is never an external assembly: a .NET type that the framework doesn't declare is not resolved, and a method that uses it is excluded from the framework, so that the framework doesn't depend on declarations that only a translation generates.

#### External Types

An external type is a type of an external assembly, other than an embedded type (see the [Translate](#translate-method) method), that is not declared in the framework. It must be a class, including a record, an interface, an enum or a structure. Another kind of type is not supported (`UnsupportedSymbolKind`). A type that the translation maps to a Dafny type of its own, or rejects with its own code, whatever assembly declares it, is not an external type either: `bool`, the integer types, `char`, `nint` and `nuint`, `float`, `double` and `decimal`, `object`, `string`, `void`, `Nullable<T>` and the tuple types. A ref struct, such as `System.Span<T>`, is not an external type: its values are views over memory that can change, which the datatype of an external type cannot represent. A use of it is not supported (`UnsupportedSymbolKind`), and a member whose declaration uses it is not declared, as a member that uses a type that is not resolved. `System.ReadOnlySpan<T>` is the exception: the framework declares it, and a member of an external type can use it as any type declared in the framework (see the [Spans](#spans) section). A type nested in an external type is an external type, if it satisfies the same conditions.

The declaration of an external type is generated by the services that the framework builder uses, with the rules of the CAWD Framework specification for the declarations it generates: its Type Declarations, Method Declarations, Type Parameter Constraints and Property Accessors sections. The only differences are the following:
+ The base class and the interfaces of the declaration are those of the .NET type that are resolved as specified above, in a compilation of the list, in the framework or as external types. The base class, if it is not `System.Object`, must be resolved, otherwise the external type is not supported. An interface that is not resolved is left out, as the framework manifest leaves out some interfaces of the types of .NET.
+ Only the members that are used are declared, unless the type is a symbol of the list given by the client, in which case all of them are. A member is used if at least one of these conditions is satisfied:
  * Translated code refers to it: a call, the read or the write of a property, the creation of an object, or a reference in a contract or an invariant.
  * A member of a type of the compilations overrides or implements it, directly or through other members. Dafny checks this member against the contract that it inherits, even if no code calls it.
  * A clause of the declaration of another used member refers to it.
+ The members that can be declared are the public methods and constructors of the type, declared by the type itself, and the accessors of its public properties other than indexers, whether the catalog has a contract for them or not, as for a class declared in the framework (see the [CAWD Framework](#cawd-framework) section). A member whose declaration cannot be generated, because one of its types cannot be resolved or is not supported, is not declared, as the framework builder excludes it. A use of a member that is not declared is not supported (`SymbolWithoutSource`).
+ An external type has no framework function, is not a collection, has no Dafny model and is not derivable. A `foreach` statement over a value of an external type is not supported, and neither is a class of the compilation that derives from it (see the [Exception Classes](#exception-classes) section).
+ An enum is declared as specified in the [Enums](#enums) section, with the constant values of its fields as its members.
+ A readonly structure is declared as a datatype without fields, as the framework declares `System.Threading.CancellationToken`, so that its default value exists. The values of a structure that is not readonly are not supported, as for the framework (see the [Readonly Structures](#readonly-structures) section), and neither is the use of its instance members (`MutableStructure`), but its static methods can be called.
+ The fields of an external type are not declared, except its `const` fields, whose uses are constants (see the [Constants](#constants) section). The equality operators of an external record are user-defined operators, which are not supported. A `with` expression on an external record class is translated with its clone method, which is declared although C# code cannot refer to it by name, and its accessors (see the [With Expression on an External Record](#with-expression-on-an-external-record) section); a `with` expression on an external structure is not supported.

An instance member of an external type is a member of the Dafny type of a receiver only if the receiver's type extends the declaration of the external type, which is the case when the external type is followed from the receiver's type, as for the computation of root methods (see the [Identifiers](#identifiers) section). A type declared in the framework only extends the bases that the framework manifest declares for it, directly or through the declared types, so a member that it inherits in .NET from an external base that the manifest doesn't declare, such as `System.Reflection.MemberInfo.Name` for a framework that declares `System.Type` without its base class, cannot be used through a value of that type, or of a class of the compilation that derives from it (`SymbolWithoutSource`). The member can be used through a value of the external type, but a value of the framework type doesn't convert to the external type either (see the [Expressions](#expressions) section).

An extension member of an external static class, a member of an `extension` block (see the [Extension Blocks](#extension-blocks) section), is not declared itself. It is represented by its implementation method, given by `IMethodSymbol.AssociatedExtensionImplementation`, which is a public static method of the static class, and is declared as such with the rules above. A use of the extension member, or of an accessor of an extension property, is translated as for an extension member with source: a call of the implementation method, with the receiver as its first argument for an instance member, and the type arguments of the block before those of the member. Since the implementation method is not a property accessor, the read of an extension property is never a pure getter, and is the call of a method. If the implementation method is not declared, because its declaration cannot be generated, a use of the extension member is not supported (`SymbolWithoutSource`).

Whether a method of an external type can throw is decided with its contract in the catalog, with the contract version of its assembly, as for a method declared in the framework (see the [Throwing Methods](#throwing-methods) section). The declarations have the `requires` and `ensures` clauses of the preconditions and postconditions of the catalog, as those of the framework (see the Contract Clauses section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). A condition that cannot be translated gives no clause and no message. The invariants of the catalog are not translated.

Each external type that the translation uses gives a `DafnyFile`, whose name is the hash of the type with the prefix of its kind, as for a translated type. Its `TokenMap` is empty: as an error reported in the framework, an error reported in the declaration of an external type has no counterpart in the C# source. The names of its declarations are stored in `IdentifiersHashTable`, as the names of translated code, with the C# names they come from.

The assemblies that contain the external types used by the translation are trusted: Dafny doesn't verify the code of their methods, and relies on their declarations alone. They are listed in the `TrustedAssemblies` member of the result (see the [TranslationResult Class](#translationresult-class)).

An external getter is the `get` accessor of a property of an external type, other than an indexer, that is declared, that is neither `virtual`, `abstract`, `override` nor declared in an interface, and that cannot throw (see the [Throwing Methods](#throwing-methods) section). Dafny doesn't verify the code of an external getter, and two assumptions are made about it:
+ An external getter has no effect: a .NET type that changes its state does it in a method, not in a getter. It is declared as a function without body, `function {:axiom} <<#name>>(): <<type>>`, or `static function {:axiom}` for a static property, where `<<#name>>` is the name its method would have and *type* the translation of the type of the property, followed by `reads *`, and by the clauses of its contract, where `result` is translated to the call of the function.
+ An external getter of an auto-property with an `init` accessor reads no mutable state: its value is fixed when the object is created. The compiler marks the `get` accessor of an auto-property with `System.Runtime.CompilerServices.CompilerGeneratedAttribute`, and the `init` accessor is given by `IMethodSymbol.IsInitOnly` of the `set` method of the property. Its function has no `reads *` clause.

A read of the property of an external getter is a call of its function, translated in place as the read of a pure getter (see the [Pure Getters](#pure-getters) section): it is not hoisted, and it can be used in a condition and an invariant (see the [Conditions](#conditions) section). A read whose function has no `reads *` clause also satisfies the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), and can be used in a lambda and in the argument of a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section). The reads of the other properties of an external type are calls of the methods of their accessors, which cannot be used in a condition, an invariant or a lambda.

The following is informative:
+ The two assumptions are about code that Dafny doesn't verify, as the contracts of the catalog are. A getter that changes the state of the program, or the backing field of an auto-property changed after the creation of the object, for example by reflection, makes the verification unsound. The attribute and the `init` accessor are part of the metadata of the type, including in a reference assembly, so that a computed property, such as `Count => list.Count`, which reads state that can change, is not mistaken for an auto-property.
+ A get-only auto-property, `{ get; }`, would read no mutable state either, but Roslyn doesn't give the private accessors of a type of a referenced assembly, and a reference assembly doesn't contain them: `{ get; private set; }`, whose value a method of the type can change, looks the same. A property can have a `set` accessor or an `init` accessor, not both, so an `init` accessor excludes a private `set` accessor. A get-only auto-property of an external type is therefore only assumed to have no effect.
+ Virtual, abstract and interface getters are excluded because an override or an implementation, possibly in a compilation of the list, would have to be a function too, and could read more than the function it overrides, which Dafny doesn't allow. A getter that can throw is excluded because a function cannot throw.
+ The contracts of the catalog are those of the documentation of the external assemblies, converted by `adpt`, so the translation library doesn't read the XML documentation files of the referenced assemblies. `adpt` writes the contract of an extension method under the documentation comment ID of its implementation method, such as `M:Ns.E.Repeat(System.String,System.Int32)`, the ID with which the translation queries the catalog, and writes no contract for the accessors of an extension property, which therefore cannot throw. Supporting a package means adding its documentation to the catalog, and releasing a catalog, and a translation library that uses it (see the [Factory](#the-factory) section).
+ External types are a fallback for classes whose code doesn't need to be verified. A data type, such as a record, is much more useful from the source of its compilation, where it has an equality function, pure getters and invariants: a tool that checks a solution gives the compilations of all its projects.
+ When a compilation of the list targets several frameworks, the client gives the compilation of the target framework that the referencing compilation uses, such as the netstandard2.0 compilation of a library referenced by a net10.0 project. Both compilations have the same assembly name and version, so they can't be in the same list.

#### Generated Code

Code produced by a code generator, such as a source generator, is not translated: it is supposed to be valid, and today's generators write no contracts. A generated member is declared without body, as a member of an external type, so that the code that uses it can be translated, and a generated type that only generated code uses gives nothing.

A syntax tree is generated if a comment before its first token contains `<auto-generated` or `<autogenerated`, compared case-insensitively, the convention of source generators, such as the System.Text.Json source generator, and of the analyzers of .NET. The `GeneratedCodeAttribute` is not used: the compiler merges the attributes of the parts of a partial type, so it doesn't tell which members were written by hand.
+ A member is generated if all its declarations are in generated syntax trees, or if it is a partial member whose implementation is in a generated syntax tree, such as a method with `[GeneratedRegex]` whose definition is written by hand. The accessors of a property are generated if the property is.
+ A type is generated if at least one of its declarations is in a generated syntax tree, and none of its other declarations declares a member, a parameter list or a type parameter constraint: the declarations written by hand only give its attributes and its bases, which a generator reads, as `partial class DataModelJsonContext : JsonSerializerContext;` with `[JsonSerializable]` attributes for the System.Text.Json source generator. All the members of a generated type are generated, and so are the types nested in it.

A generated type is never translated:
+ When it is listed, it is skipped, as an embedded type (see the [Translate](#translate-method) method): it gives no `DafnyFile`, and no unsupported feature.
+ When it is a dependency of translated code, it is declared as an external type (see the [External Types](#external-types) section), with the following differences:
  * All its declared members are declared, whether they are used or not. They are its methods, constructors and property accessors that are public, internal or protected internal, declared by the type itself, rather than only the public ones, since the code that uses them can be in the same assembly. The implicit parameterless constructor that C# provides for a class, or a record class, with no constructor is one of them, unless the class is abstract. The other members that C# generates for a record are not declared. As for an external type, a member whose declaration cannot be generated is not declared, and a use of a member that is not declared is not supported (`SymbolWithoutSource`).
  * Each declared method or accessor can throw, unless it overrides or implements a method declared elsewhere, whose rule it follows so that it has the same Dafny signature (see the [Throwing Methods](#throwing-methods) section): throwing an exception is a normal way of dealing with errors, which generated code is allowed to use. Generated code has no entry in the contract catalog, so the rule of external types, under which a method without entry cannot throw, doesn't apply.
  * Its fields are not declared. The use of a field that is not constant, including in a pattern or an object initializer, is not supported (`SymbolWithoutSource`).
  * Its assembly is not a trusted assembly, since it is a compilation of the list.
  * Its base class, if it is not `System.Object`, must be resolved, as for an external type, but it is not checked as the base class of a translated class: a generated type can derive from an external type, such as `JsonSerializerContext`.

A use of a generated type or member is translated as the use of a member of an external type: the read of a property of a generated type is a call of the method of its accessor, which cannot be used in a condition, an invariant or a lambda (see the [Conditions](#conditions) and [Lambda Expression](#lambda-expression) sections). A class of the compilation cannot derive from a generated type (`FrameworkBaseClass`), since its constructors would have to initialize fields that are not declared.

The following uses of a generated type have additional rules, which also apply to an unverified type (see the [Unverified Code](#unverified-code) section):
+ The default value of a readonly structure, including its creation with no constructor, is the value of its datatype without fields, whatever the fields of the structure are.
+ The use of an instance member or of a constructor of a structure that is not readonly is not supported (`MutableStructure`), as for an external type: only its static methods can be called.
+ An object initializer of a class assigns each member with its `set` or `init` accessor after the creation, since a class that is not translated has no initializer constructor (see the [Object and Collection Initializers](#object-and-collection-initializers) section). An object initializer of a structure is not supported (`NestedInitializer`).
+ A `with` expression on a value of the type is not supported (`UnsupportedExpression`), and neither is the comparison of two values of a record with `==`, `!=` or `Equals` (`UserDefinedOperator`), since the members that C# generates for a record are not declared.

A generated member of a type that is not generated, such as a partial method implemented by a source generator, is not translated either: its body and its attributes, such as `[GeneratedRegex]` on its definition written by hand, are not examined, and it is declared without body.
+ A method or an accessor of a class, an interface or a structure is declared without body, as the members of an external type are, with the frame clause of all methods and no `requires` or `ensures` clause: in the trait of a class or an interface, and in the datatype of a structure, where an instance method has the `{:axiom}` attribute. An instance method of a class that is not abstract is also redeclared in the class of the type, with the `{:axiom}` attribute, since Dafny requires a class to implement the methods without body of its traits, as for an external class. A member whose declaration cannot be generated is not declared, and a use of it is not supported (`SymbolWithoutSource`).
+ It can throw, with the rule of the methods of a generated type.
+ The read of a generated property is a call of the method of its accessor, as for a property of a generated type.
+ A generated field, constructor, operator or conversion of a type that is not generated is not supported (`SymbolWithoutSource`), whether it is used or not.

A generated member of an extension block, or an accessor of a generated extension property, is declared as its implementation method (see the [Extension Blocks](#extension-blocks) section), whether its static class is generated or not: a static method without body, with the name, the type parameters and the parameters of the implementation method, declared under the rules above for the member itself. The read of a generated extension property is a call of this method, not a function call. The guard polyfills of a generated class are not declared, since their calls are translated as calls of the .NET methods. These rules also apply to an unverified extension member (see the [Unverified Code](#unverified-code) section), whose contracts are those of its documentation comment.

A parameter of a generated or unverified member that is a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), or the receiver of its extension block, is declared with the type of sequence parameters, and its argument follows the same rules as in a call of a translated member. In generated code only, whose nullable context is disabled by default, a parameter of type `IEnumerable<T>` without nullable annotation is a sequence parameter too: its argument cannot be `null`. A generated or unverified member that uses `IEnumerable<T>` in any other way in the types of its parameters or in its return type, such as `IEnumerable<T>?` or `Task<IEnumerable<T>>`, is not declared, and neither is a member with a sequence parameter that overrides or implements a method where it is not one: a use of such a member is not supported (`SymbolWithoutSource`), and the other members of its type can be used.

The following is informative:
+ Whether a member was written by hand or produced by a generator is decided by its syntax tree only. A developer who wants hand-written code to be left out of the verification can use the `<unverified>` documentation tag (see the [Unverified Code](#unverified-code) section).
+ A generator that doesn't write the `<auto-generated` comment produces code that is translated as hand-written code.
+ The C# compiler also treats files named like `*.g.cs`, `*.generated.cs` or `*.designer.cs` as generated, for example for their nullable context. The translation library doesn't use file names: a source generator always writes the comment, and a file written by hand can have such a name.

#### Unverified Code

A developer can exclude a type or a member written by hand from the verification with the `<unverified>` tag of its documentation comment, whose content describes why:

```cs
/// <unverified>Only called by the System.Text.Json source generator.</unverified>
internal sealed class ConditionSourceJsonConverter : JsonConverter<ConditionSource>
```

The content of the tag is not parsed or interpreted. An unverified type or member is handled as generated code (see the [Generated Code](#generated-code) section): it is not translated, it gives nothing if translated code doesn't use it, and it is declared without body if translated code uses it. An unverified member is trusted, not verified: nothing checks that its code satisfies its declaration.

A type is unverified if the documentation comment of at least one of its declarations has an `<unverified>` tag, or if it is nested in an unverified type. A member is unverified if the documentation comment of one of its declarations has the tag, such as either part of a partial method, or if its type is unverified. The accessors of a property are unverified if the property is. A type or a member that is both generated and unverified follows the rules of generated code.

An unverified type is handled as a generated type, and an unverified method or property of a type that is not unverified as a generated member of a type written by hand, with the following differences:
+ Its declaration has a `requires` clause for each of its preconditions and an `ensures` clause for each of its postconditions, written with the rules of the [Contracts](#contracts) section, as for a translated member: the preconditions are obligations of the caller, checked at each call, and the postconditions are assumptions, which nothing proves. The contracts are read from the documentation comment of the member itself, as for a translated member: a member that implements or overrides a member with contracts must restate them, as a translated member must, so that Dafny accepts its declaration as an implementation of that member. A static method, which Dafny declares without body only as an axiom, has the `{:axiom}` attribute.
+ It can throw unless it has the `<nothrow>` tag (see the [Throwing Methods](#throwing-methods) section), or it follows the rule of the method it overrides or implements, as a generated member does.
+ An unverified field, constructor, operator, conversion or event of a type that is not unverified is not supported (`UnsupportedUnverifiedMember`), whether it is used or not: the declaration of a field or a constructor is not enough for the code of the type, whose constructors must initialize all its fields.
+ An unverified member of a type that has invariants, immutable or mutable (see the [Invariants](#invariants) and [Invariants Over Mutable State](#invariants-over-mutable-state) sections), is not supported (`UnsupportedUnverifiedMember`): it could write the fields of the type without the checks that keep its invariants, which the other members assume. The whole type can be unverified.
+ As a generated type, an unverified type cannot be the base class of a class of the compilation (`FrameworkBaseClass`), its fields are not declared, and the read of one of its properties is the call of the method of its accessor.

Each unverified type and member that carries the tag, in a type that is listed or translated, is reported in the `UnverifiedSymbols` member of the result (see the [TranslationResult Class](#translationresult-class)), whether translated code uses it or not, so that a client can tell that the verification of a code base is not complete. The members and nested types of an unverified type are not reported separately.

The following is informative:
+ A typical use is a class that only a generator or a framework calls, such as a JSON converter, whose translation would need features that are not supported, such as an external base class or ref structs, for little value.
+ The C#V Analyzer specification describes the tag in its New Tags section.

### Versioning

This is version 2.0 of the specification.

Future versions of the specification must update the version number as follows:
+ If features are added, only the minor version number is incremented.
+ If existing features are modified or removed, the major version number is incremented, and the minor version number is reset to zero.

## Overall Specifications

The following considerations apply:
+ Unless specified otherwise, classes are thread-compatible:
  * Public methods of a given instance must not be called concurrently; the client is responsible for serializing these calls. The library behavior is unspecified otherwise.
  * Calls may be made from any thread, including threads other than the one that created the instance.
  * Public methods of separate instances can be called concurrently.
+ Properties are thread safe: they can be read at any time, including while a method of the same instance is executing.
+ Unless specified otherwise, all reference types, including `String`, are non-nullable. If a null reference is passed to a public method, the method throws `ArgumentNullException`.
+ Unless specified otherwise, matching two strings is done using ordinal string comparison.
+ When a method validates both its arguments and the instance state, arguments are validated first: if both are invalid, the exception thrown is the one for the arguments.

All names for parameters or members are provided in PascalCase format for simplicity. This doesn't preclude the actual name casing in the implementation. For example, camelCase is a usual choice for parameters. This specification doesn't attempt to enforce casing.

## The Factory

The `TranslatorFactory` class is a static class with one public method, `Create`. This method takes the following parameters:
+ `Options`: a set of options stored in an instance of the `TranslatorOptions` class, described in the [TranslatorOptions Class](#translatoroptions-class).

The method reads the framework manifest embedded in the translation library, and creates the framework description from it (see the [CAWD Framework](#cawd-framework) section). A released translation library always contains a valid manifest. The manifest is missing only in a build made before the first run of the framework builder (see the Embedding in the Translation Library section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)): the method then throws `InvalidOperationException`, with the message `The CAWD framework is missing: run the framework builder, then build the translation library again.` The method also throws `InvalidOperationException` if the version of the contract catalog that the translation library uses, as given by the informational version of the catalog assembly, is not the `CatalogVersion` of the manifest: the contract catalog is a separate package, which NuGet can resolve to another version. The message is `The framework was built with version <manifest> of the contract catalog, but version <loaded> is loaded.`

Then the method creates an instance of the `Translator` class, initializes it with the provided values and the framework description, and returns that instance.

### `TranslatorOptions` Class

This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.
+ `DafnyVersion`: A string that represents the version of Dafny to translate to. If not set at creation, the default is `4.11.0`. Only this value is supported. Setting it to a different value throws `NotSupportedException`, an indication to the client that the translation they are trying to attempt is not supported.
+ `NativeIntegerSize`: the size of the `nint` and `nuint` types (see the [Types](#types) section), a value of the public `NativeIntegerSize` enum, which has two values: `Bits32` and `Bits64`. If not set at creation, the default is `Bits64`. Setting it to a value that is not defined in the enum throws `ArgumentOutOfRangeException`.
+ `Heartbeat`: an `Action<int>` callback that the [Translate](#translate-method) method calls from time to time, to signal that the translation is still running, or `null`. If not set at creation, the default is `null`, and no signal is given. The callback is described in the [Heartbeat](#heartbeat) section.

#### Heartbeat

The `Translate` method calls the `Heartbeat` callback of the options, if it is not `null`, on the thread that called `Translate`:
+ At the start of the translation, before the first symbol is translated.
+ At the start of the translation of each type, listed or dependency.
+ Before the translation of each member of a type.
+ At the end of the translation, after the last symbol and its dependencies are translated, and before the method returns.

The argument of the callback is an estimate of the progress of the translation, as a percentage from 0 to 100. The total amount of work is not known in advance, since the dependencies of the translated symbols are discovered during the translation (see the [Translate](#translate-method) section). The estimate is therefore based on the types known so far, the listed types and the dependencies already discovered, each weighted by the length of its source, without the source of its nested types, which are translated as separate types. A type without source, such as an external type, weighs almost nothing. Within the type being translated, each member advances the estimate by the length of its source. The estimate guarantees the following, within one call of `Translate`:
+ It never decreases from one call to the next. Several consecutive calls can have the same value.
+ It is at most 99 in all calls but the last, since a dependency can still be discovered.
+ It is 100 in the last call, and only in that call.

The exact values, and the number of calls, are not specified, and may change between versions of the library.

The callback must return quickly, and must not throw, with one exception: it can throw `OperationCanceledException`, or a type derived from it, to cancel the translation, for example with `CancellationToken.ThrowIfCancellationRequested`. The translation doesn't catch the exceptions the callback throws, cancellation or not: the exception ends the translation, the `Translate` method releases the resources it holds, and the exception is thrown to its caller unchanged. No `TranslationResult` is returned, and no unsupported feature is reported for the code being translated when the exception was thrown.

## `TranslationResult` Class

This class represents the result of a translation. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Status` | `TranslationStatus` | The status, indicating success or failure |
| `DafnyFiles` | `ImmutableArray<DafnyFile>` | The collection of files to give to the Dafny compiler |
| `IdentifiersHashTable` | `ImmutableDictionary<string, CSharpIdentifier>` | The dictionary that a client can use to recover a C# identifier from a generated Dafny identifier. The hash (with its prefix) is the key, the `CSharpIdentifier` value contains the identifier and the same identifier with all prefixes |
| `UnsupportedFeatures` | `ImmutableArray<Unsupported>` | The unsupported features found during the translation, in the order they were found. Empty if the translation is successful |
| `UnsupportedFeature` | `Unsupported` | The first element of `UnsupportedFeatures`, or the empty value if the list is empty |
| `TrustedAssemblies` | `ImmutableArray<TrustedAssembly>` | The external assemblies whose types the translation declares from the contract catalog, without translating their code (see the [External Types](#external-types) section), sorted by name with ordinal comparison. Empty if the translation uses no external type |
| `UnverifiedSymbols` | `ImmutableArray<UnverifiedSymbol>` | The types and members with an `<unverified>` tag in the listed and translated types, which are excluded from the verification (see the [Unverified Code](#unverified-code) section), sorted by name with ordinal comparison. Empty if there is none |

If `Status` is anything else than `TranslationStatus.Success` the content of `DafnyFiles`, `IdentifiersHashTable` and `TrustedAssemblies` is undefined. It may contain a partial translation, or be empty, and this can change from one implementation to the other.

If `Status` is `TranslationStatus.Unsupported`, `UnsupportedFeatures` contains at least one element, and each element gives the code of a feature that is not supported, a message explaining it, and its location. The translation doesn't stop at the first unsupported feature: it resumes after each one, so that the list reports as many of them as it can, as specified in the [Error Recovery](#error-recovery) section. `UnsupportedFeature` is the first element of the list, for clients that need only one. Otherwise, `UnsupportedFeatures` is empty and `UnsupportedFeature` is the empty value.

`DafnyFiles` contains one file for each translated class or interface, including dependencies that were not listed, and for each external type that the translation uses (see the [Translate](#translate-method) method). The files do not include each other: the client gives all of them to Dafny together, with the [CAWD framework](#cawd-framework), and Dafny treats them as a single program.

### `TranslationStatus` enum

| Name | Meaning |
| ---- | ------- |
| Success | Translation was successful |
| Unsupported | At least one unsupported feature was encountered during translation |

### `TrustedAssembly` Class

This class represents an external assembly whose types the translation declares without translating their code. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Name` | `String` | The name of the assembly, as referenced by the compilation |
| `Version` | `Version` | The version of the assembly referenced by the compilation |
| `ContractVersion` | `Version` | The version of the contracts of the assembly in the contract catalog, used for its declarations (see the [External Assemblies](#external-assemblies) section) |

If the compilations of the list reference several versions of the same assembly, each version that the translation uses is listed.

### `UnverifiedSymbol` Class

This class represents a type or a member excluded from the verification with the `<unverified>` tag. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Name` | `String` | The name of the type or the member, as given by `ISymbol.ToDisplayString()`, such as `CSharpV.Models.ConditionSourceJsonConverter` |
| `Description` | `String` | The content of the tag, with its leading and trailing white space removed, and each sequence of white space characters replaced by a single space |
| `Location` | `Location` | The location of the name of the type or the member in the C# code. For a type with several declarations, the location of the first declaration that has the tag |

The empty value for the object is `string.Empty`, `string.Empty` and `Location.None`.

### `DafnyFile` Class

This class represents a file intended to be compiled with the Dafny compiler. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Name` | `String` | The file name (not a path): the hash, with its prefix, of the class, interface, enum or structure translated in the file, followed by the `.dfy` extension. For example, the file of class `T:My.Namespace.Foo` is `c_985e960edf4f891a.dfy`. Without the extension, the name is a key of `IdentifiersHashTable`. |
| `Content` | `String` | The file content |
| `TokenMap` | `ImmutableArray<TokenMapping>` | The mapping of Dafny tokens in `Content` to their counterparts in the C# source, as specified in the [Token Mapping](#token-mapping) section. Empty for the file of an external type |

### `TokenMapping` Class

This class associates a Dafny token with its counterpart in the C# source. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `DafnySpan` | `TextSpan` | The span of the token in the `Content` of the `DafnyFile` |
| `CSharpFilePath` | `String` | The path of the C# file that contains the counterpart, as given by `SyntaxTree.FilePath`. A `DafnyFile` can have counterparts in several C# files, for example with a partial class (see the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section) |
| `CSharpSpan` | `TextSpan` | The span of the counterpart in the file at `CSharpFilePath`. Its length is zero if the counterpart is approximate |

Spans are used rather than `Location` objects so that a client can keep a translation result without keeping the C# syntax trees alive.

### `CSharpIdentifier` Class

This class represents the various strings used for an identifier. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Source` | `String` | The C# identifier (in the case of a method, the bare name, not the signature). |
| `FullIdentifier` | `String` | The identifier with all prefixes as specified in the [Identifiers](#identifiers) section |

### `Unsupported` Class

This class represents an unsupported feature message. This class is public and only contains properties. All properties are set when an instance is created, and cannot be modified later.

| Name | Type | Comment |
| ---- | ------ | ------- |
| `Code` | `UnsupportedCode` | The code of the unsupported feature (see the [Unsupported Feature Codes](#unsupported-feature-codes) section) |
| `Message` | `String` | The detail of what is not supported |
| `Location` | `Location` | The location in the C# code of the unsupported feature. For a feature in a condition of a contract, it is the location of the text of the feature in the `condition` attribute of the documentation comment |

The empty value for the object is `UnsupportedCode.None`, `string.Empty` and `Location.None`.

`Message` begins with the identifier of the code, followed by `: ` and the detail, such as `CAWD4002: goto case is not supported.` The identifier of a code is `CAWD` followed by its value in four decimal digits. The client can show the message as is: the identifier refers the user to the help page of the code. The detail that follows the identifier is chosen by the implementation, and is not part of this specification: it can change from one version to another, while the code and its identifier don't.

### `UnsupportedCode` Enum

This public enum gives a stable code to each unsupported feature, so that a user can find the help page of the feature, which describes it and suggests workarounds. Its members and values are listed in the [Unsupported Feature Codes](#unsupported-feature-codes) section. The following rules apply to all versions of the library:
+ The underlying type is `int`, and each member has an explicit value.
+ The name and the value of a member never change, and a value is never reused for another feature.
+ A member is never removed. When a feature becomes supported, its member remains, but the library no longer uses it: the specification lists it as obsolete, and its help page states that the feature is supported since a given version.
+ A new unsupported feature gets a new member, with the next free value in the range of its area.
+ `None`, with the value 0, is used only by the empty value of `Unsupported`.

Each code has a help page, named after its identifier, such as `CAWD4002.md`, in the documentation of the translation library.

## `Translator` Class

The `Translator` class provides two public methods: [Translate](#translate-method) and [OpenFrameworkLibrary](#openframeworklibrary-method).

Unlike other classes (see the [Overall Specifications](#overall-specifications) section), `Translator` is thread safe: the `Translate` method of the same instance can be called concurrently from several threads, so that a client can create one translator and share it. Each call has its own state, and the state shared between calls, the options and the framework description, is either immutable or safe for concurrent access. Concurrent calls can be given the same compilations, which Roslyn allows to be read from several threads. If the options have a `Heartbeat` callback, concurrent calls call it concurrently, each from its own thread and with the progress of its own translation (see the [Heartbeat](#heartbeat) section).

### Constructor

The (only) constructor is internal to make sure only the `TranslatorFactory` class can create instances of `Translator`.

It takes as parameters values provided to the `Create` method of `TranslatorFactory`.

### `OpenFrameworkLibrary` method

`static Stream OpenFrameworkLibrary()`

The method is static, so that a client can obtain the library without creating a translator. It returns a new read-only stream on the content of the Dafny library of the framework, `CawdFramework.doo`, embedded in the translation library. The caller disposes of the stream. Each call returns a new stream, positioned at the beginning, so that the method can be called concurrently.

The translation library doesn't write the library to a file. The client writes the content of the stream to a file of its choice, which it can keep between translations of the same version of the translation library, and gives its path to Dafny with the `--library` option. Dafny requires a file with the `.doo` extension.

If the resource is missing, which results from a build made before the first run of the framework builder, or from an error in the packaging of the translation library, the method throws `InvalidOperationException`, with the message of the factory for a missing manifest (see [The Factory](#the-factory) section).

### `Translate` method

`TranslationResult Translate(ReadOnlySpan<Compilation> compilations, ReadOnlySpan<ISymbol> symbols)`
+ `compilations`: the compilations whose code can be translated, such as the compilations of the projects of a solution. If it is empty, if any of its elements is `null`, or if two of its elements have assemblies with the same name, compared case-insensitively, and the same version, the method throws `ArgumentException`.
+ `symbols`: the collection of symbols to translate. It can be empty. If any element of symbols is `null`, the method throws `ArgumentException`.

`TranslationResult Translate(Compilation compilation, ReadOnlySpan<ISymbol> symbols)`

This overload translates with a list that contains only `compilation`. If `compilation` is `null`, it throws `ArgumentNullException`.

It is the responsibility of the caller to ensure that the symbols belong to the compilations. The symbols of the compilations of the list, and the symbols of other assemblies, are resolved as specified in the [Referenced Assemblies](#referenced-assemblies) section.

The method declares the following variables:
+ `UnsupportedFeatureList`: the list of `Unsupported` objects describing the unsupported features encountered, in the order they were found. Initially empty. An unsupported feature is added to the list as specified in the [Error Recovery](#error-recovery) section, which also says where the translation resumes.
+ `UnsupportedSymbolSet`: the set of symbols found to be unsupported (see the [Error Recovery](#error-recovery) section). Initially empty.
+ `IdentifiersHashTable`: a dictionary associating each hash identifier to its C# origin (see the [Identifiers](#identifiers) section).

The method creates the hash algorithm with `SHA256.Create()` and disposes of it before returning.

The method enumerates symbols in the provided list, and for each of them:
+ If the symbol is an embedded type, there is nothing to translate, and the symbol is skipped, as a symbol declared in the framework: it gives no `DafnyFile`, whether it has a source or not, and whatever its kind. An embedded type is a type that has the `Microsoft.CodeAnalysis.EmbeddedAttribute` attribute, the class `Microsoft.CodeAnalysis.EmbeddedAttribute` itself, which source generators declare without the attribute, or a type nested in an embedded type, at any depth, such as a private helper class of a polyfill (see the [Attributes](#attributes) section).
+ If the symbol is a generated type, it is not translated, and is skipped: it gives no `DafnyFile`, and no unsupported feature. If translated code uses it, it is declared when it is required as a dependency (see the [Generated Code](#generated-code) section).
+ If the symbol type is not supported (see the [Translation To Dafny](#translation-to-dafny) section), an unsupported feature is added to `UnsupportedFeatureList`, the symbol is added to `UnsupportedSymbolSet`, and enumeration continues with the next symbol. Currently, the supported symbol types are classes, including records (see the [Records](#records) section), interfaces, enums (see the [Enums](#enums) section), readonly structures, including readonly record structures (see the [Readonly Structures](#readonly-structures) section), and delegate types (see the [Delegate Types](#delegate-types) section). Each of them can be a nested type (see the [Nested Types](#nested-types) section).
+ If the symbol has no source, it is resolved as specified in the [Referenced Assemblies](#referenced-assemblies) section:
  * A symbol of another compilation of the list is replaced by its symbol in that compilation, and the following rules apply to it.
  * A symbol declared in the [CAWD framework](#cawd-framework) gives nothing to translate, and is skipped.
  * An external type gives its declarations, in one `DafnyFile`. If they cannot be generated, an unsupported feature is added to `UnsupportedFeatureList`, the symbol is added to `UnsupportedSymbolSet`, and enumeration continues with the next symbol.
  * Otherwise, this is not supported. An unsupported feature with `Location.None` is added to `UnsupportedFeatureList`, the symbol is added to `UnsupportedSymbolSet`, and enumeration continues with the next symbol.
+ Otherwise, attempts a translation. See the [Translation To Dafny](#translation-to-dafny) section for details. Each translation emits one `DafnyFile`. The unsupported features found during the translation are added to `UnsupportedFeatureList`, and the translation resumes after each of them, as specified in the [Error Recovery](#error-recovery) section. Enumeration then continues with the next symbol.

Translating a symbol may require other symbols, its dependencies. Currently, the dependencies of a class, an interface or a structure are:
+ The classes and interfaces in its *bases*.
+ The classes, interfaces, enums and structures used as types in its methods and constructors: parameter types, return types, types of local variables, and types of its fields, including as elements of tuples, arrays and nullable value types.
+ The classes that declare the fields accessed in its methods and constructors (see the [Field Access](#field-access) section).
+ The classes and interfaces used as type arguments or as constraints of type parameters, anywhere in its declaration (see the [Types](#types) and [Type Parameters](#type-parameters) sections).
+ The classes and interfaces that declare the methods called in its methods and constructors (see the [Call](#call) section).
+ The classes created in its methods and constructors (see the [Creation](#creation) section), and the structures whose constructors they call.

An enum has no dependencies. The dependencies of a delegate type are the types of the parameters and of the result of its `Invoke` method, and the bounds of its type parameters. The dependencies of an external type are the types of its declaration: its base class and interfaces, and the types of the signatures and clauses of its declared members, those that are used (see the [External Types](#external-types) section). The dependencies of a generated type are those of an external type, and a generated type that is a dependency is declared as specified in the [Generated Code](#generated-code) section, whether it was listed or not. An embedded type is never a dependency, and neither is the class of a guard polyfill when the only use of the class is a call of a guard polyfill (see the [Argument Guards](#argument-guards) section).

A dependency that is not already translated, or being translated, is translated as if it had been listed, with the same rules, including those for unsupported symbol types and symbols with no source. In particular, a dependency declared in the framework is not translated, and a dependency of another compilation of the list is translated from its source. As a result, a successful translation, together with the framework, is a complete Dafny program: every type that the generated code refers to is defined in `DafnyFiles`, translated or declared as an external type, or in the framework.

The method returns a `TranslationResult` object filled with the result of the translation:
+ `TranslationStatus.Success`, all emitted `DafnyFile` objects, `IdentifiersHashTable` and the trusted assemblies if `UnsupportedFeatureList` is empty.
+ `TranslationStatus.Unsupported` and the content of `UnsupportedFeatureList` otherwise, after removing duplicates as specified in the [Error Recovery](#error-recovery) section.

Symbols are translated in the order they are listed, and a dependency that is not listed is translated when it is first needed. The external and generated types are declared after all the other types, when the members that translated code uses are known. Since a declaration can use other members, their set is extended until it no longer changes. It depends only on the code to translate, the framework and the contract catalog, so the same input always gives the same declarations. Within a symbol, the order of translation is stable for a given version of the library, but may change between versions and is not necessarily the order of appearance in the C# code.

Each symbol is translated at most once: a symbol that is listed several times, or that is a dependency of several symbols, appears only once in the Dafny code.

During the translation, the method calls the `Heartbeat` callback of the options, if it is set, as specified in the [Heartbeat](#heartbeat) section.

#### Error Recovery

When the translation meets a feature that is not supported, it doesn't stop. It adds the feature to `UnsupportedFeatureList`, abandons the smallest unit of code that contains it, and resumes with the next unit, so that one translation reports as many unsupported features as it can. Since the status is then `Unsupported`, the content of `DafnyFiles` is undefined (see the [TranslationResult Class](#translationresult-class) section), and an abandoned unit can leave it incomplete or invalid.

The units, from the largest to the smallest, are:
+ **Type**: a listed symbol, or a dependency. An unsupported feature in the declaration of the type itself, outside its members, such as an unsupported kind, modifier, attribute or base, abandons the type: none of its members are translated, and the translation resumes with the next symbol.
+ **Member**: a method, a constructor, a property, an indexer, a field, an event or an enum member, including the members that the translation generates from a declaration, such as the members of a record. An unsupported feature in the declaration of the member, outside its body and its contracts, such as an unsupported modifier, attribute, type parameter, parameter or return type, abandons the member, and the translation resumes with the next member of the type. A nested type is a type, not a member: it is translated as specified in the [Nested Types](#nested-types) section, with its own units.
+ **Contract condition**: each condition of a `<precondition>`, `<postcondition>` or `<invariant>` tag, and each `<exception>` tag (see the [Contracts](#contracts) section). An unsupported feature in the condition abandons it, and the translation resumes with the next condition.
+ **Statement**: each statement of a block, at any depth, including the statements of a block that is itself the body of a statement, such as the branches of an `if` statement or the body of a loop. An unsupported feature abandons the innermost statement that contains it, and the translation resumes with the next statement of the same block. For example, an unsupported expression in the `then` branch of an `if` statement abandons only the statement of that branch that contains it: the other statements of the branch, the `else` branch and the condition are still translated. The expression body of a member, of a lambda or of a local function, and the initializer of a field or of an auto-property, are statements for this rule.
+ **Expression**: each direct sub-expression of an expression that has several, such as the operands of a binary operator, the arguments of a call or of a creation, the elements of a collection expression, the holes of an interpolated string, or the arms of a `switch` expression. An unsupported feature in one of them doesn't prevent the others from being translated, so that a call with three unsupported arguments gives three unsupported features. The expression that contains them is then abandoned, and so is the statement or the condition that contains it, as above.

An unsupported feature of the expression itself, rather than of one of its sub-expressions, such as an unsupported operator, abandons the expression, and its sub-expressions may not be translated. Several unsupported features can be reported for the same node, for example an unsupported operator and an unsupported type of one of its operands.

An abandoned unit doesn't make the following units unsupported. In particular:
+ A local variable declared by an abandoned statement can be used by the following statements, as if its declaration had been translated.
+ A member whose body or contracts contain an unsupported feature can be called, overridden or implemented by other members, as if its translation had succeeded.
+ The numbering of the temporary variables and of the generated names, such as `q_<<k>>` and `j_<<k>>` (see the [Foreach Statement](#foreach-statement) section), and the other state of the translation of a method, are left consistent for the units that follow, whatever the content of the abandoned units.

##### Unsupported Symbols

Some unsupported features are caused by a symbol rather than by the code that uses it: the symbol has no source and is not resolved (see the [Referenced Assemblies](#referenced-assemblies) section), its kind is not supported, its type is not supported, or its declaration contains an unsupported feature that abandons it as a type or a member. When such a feature is found, the symbol is added to `UnsupportedSymbolSet`, in addition to the feature being added to `UnsupportedFeatureList`.

When the translation later needs a symbol of `UnsupportedSymbolSet`, at any location, the unit that needs it is abandoned as for an unsupported feature, but nothing is added to `UnsupportedFeatureList`. As a result, an unsupported symbol is reported once, at the first location where it is found, and not again at each of its uses. For example, a property of a referenced assembly that has no source, and is not declared in the framework, is reported at its first use only.

##### Duplicates

Before the result is returned, an element of `UnsupportedFeatureList` that has the same `Code`, `Message` and `Location` as a previous element is removed. This happens when the same code is translated more than once, for example the body of a `do` statement (see the [Do Statement](#do-statement) section). The order of the remaining elements is not changed.

The following is informative:
+ The order of the list is the order in which the units are translated, which is stable for a given version of the library (see the [Translate](#translate-method) method), but is not necessarily the order of the C# source.
+ The number of reported features measures the work needed to support a code base only roughly: abandoning a unit can hide unsupported features of the code it contains, which a later translation, once the first feature is supported, reports.
+ The services that the framework builder uses (see the [CAWD Framework](#cawd-framework) section) are not changed: they still return an `Unsupported` object rather than throw, and the builder still excludes the method and reports a warning.

## Translation To Dafny

A symbol is translated from its syntax node, or from each of its syntax nodes for a partial class or interface (see the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section). For all the properties of that node that represent other nodes or tokens, the following applies:
+ A node that refers to a symbol with no source, such as a base class from another assembly, is not supported, unless the symbol is resolved as specified in the [Referenced Assemblies](#referenced-assemblies) section: in another compilation of the list, in the [CAWD framework](#cawd-framework) or as an external type. The types listed in the [Types](#types) section, such as `int`, are an exception, and so are the constants described in the [Constants](#constants) section.
+ If the translation section specifies how the property is translated, then this specification applies.
+ If the translation section specifies "is ignored" then the property can have any content.
+ Otherwise the property must be "empty", in the following sense:
  * If a collection of nodes or tokens, the collection must be empty.
  * If a node, it must be `null`.
  * If a token, it must be `None`.

For example, class modifiers (`public`, `private` ...) are ignored. Attributes are a general exception, wherever they appear: they are ignored if the [Attributes](#attributes) section lists them, and not supported otherwise. Therefore the section dedicated to translating a `class` will state that "modifiers are ignored" and will not speak about attributes.

For each symbol the section that describes its translation begins with a pattern, which shows the node syntax, and gives the translation result. Patterns and translation results are written in code blocks, with the following convention:
+ `<<entity>>` is an entity. In a pattern, it names a part of the node, and the section explains how that part is translated. In a translation result, it stands for the translated content of that entity.
+ `<<#name>>`, in a translation result, is an identifier replaced by its hash (see the [Identifiers](#identifiers) section).
+ Everything else is literal text, written as shown. Spacing and line breaks show the expected layout, but are not significant to Dafny.

In the text of a section, entities are written in italics, such as *members*.

For example, the pattern that begins the [Class](#class) section is:

```text
<<modifiers>> class <<name>> : <<bases>> { <<members>> }
```

This pattern declares that *modifiers*, *name*, *bases* and *members* represent entities, and the section explains how to translate them. For example the sections will state that "*modifiers* are ignored".

The pattern doesn't care whether a keyword or token is optional. In the class example above `:` is optional, but is stated nonetheless so that what *bases* represent is unambiguous.

When the description of a translation uses "must" it means that if the C# code doesn't fulfill the requirement this is unsupported. A corresponding unsupported feature is added to `UnsupportedFeatureList`, and the unit of code that contains it is abandoned, as specified in the [Error Recovery](#error-recovery) section. The code of the message is the one that the [Unsupported Feature Codes](#unsupported-feature-codes) section gives for the requirement, or for the section that states it.

For example, the translation result of a method that returns a value, without type parameters, begins with:

```text
method <<#name>>(<<parameters>>) returns (result: <<returnType>>)
```

Here `<<#name>>` is the hash of the method signature, with the `m_` prefix, while *parameters* and *returnType* are replaced by their translated content.

### Identifiers

The library translates C# identifiers to Dafny by converting them to "hashed" identifiers, and keeping a dictionary to map them back so that Dafny errors can be converted to their C# identifiers meaningfully. This has the benefit that `result` in Dafny methods returning a value never clashes with a C# name.

The choice of using a hash is to ensure that escaping names that mix `<`, `>` and `.` does not become complicated.

The hashing works as follows:
+ Each identifier has a fully prefixed form, built from the documentation comment ID that Roslyn provides with `ISymbol.GetDocumentationCommentId()`:
  * A class or an interface is represented by its documentation comment ID, for example `T:My.Namespace.Foo` or `T:My.Namespace.IFoo`.
  * A method is represented by the signature of its root method. The signature of a method is the part of its documentation comment ID that follows the name of the containing type and its dot. For example, the signature of the method with the documentation comment ID `M:My.Namespace.Foo.test(System.Int32)` is `test(System.Int32)`. The root method is found by following, from the method, the method that it overrides (`OverriddenMethod`) or the interface method that it implements, until a method that does neither is reached, and by taking the `OriginalDefinition` of that method. For a method of a class or an interface declared in the framework, only the base class and the interfaces that the framework manifest declares for it are followed, and for a method of an external type, only those of its declaration (see the [External Types](#external-types) section) (see the [CAWD Framework](#cawd-framework) section). For a method of another type, its direct base class and interfaces are followed, and the bases that are followed from them by the same rules: a base that a class of the compilation inherits through a type declared in the framework, without the framework manifest declaring it for that type, is not followed. .NET types often implement several interfaces that declare the same member, such as `ICollection<T>.Count` and `IReadOnlyCollection<T>.Count` for `List<T>.Count`, and the framework declares only some of them. A method must have only one root method. The containing type is left out, and the root method is used, so that a method that implements an interface method, or that overrides a base method, has the same Dafny name as that method: Dafny requires it. With generic types, this matters even when the signatures look different: in a class that implements `IBox<int>`, the method `Set(System.Int32)` implements the method of `IBox<T>` with the signature ``Set(`0)``, and both are named after ``Set(`0)``. As a consequence, method names are unique only within a type: methods with the same signature in unrelated types have the same Dafny name.
  * A root method that belongs to an external type (see the [External Types](#external-types) section), and that hides a public instance method with the same signature of a base class or an interface that is followed from its type, is represented by its full documentation comment ID, for example `M:System.Collections.Generic.IEnumerable`1.GetEnumerator`, which hides `IEnumerable.GetEnumerator`. The methods that override or implement it are represented as it is, since it is their root method. The two methods have different Dafny names, as they are different methods in C#, often with different return types.
  * The implementation method of a virtual or overriding method (see the [Method](#method) section) is represented by the full documentation comment ID of the C# method, for example `M:My.Namespace.Foo.test(System.Int32)`. It is unique for each method, so that no other type declares an implementation method with the same name.
  * A field is represented by its documentation comment ID, for example `F:My.Namespace.Foo.count`.
  * The accessors of a property are methods, with their own documentation comment IDs, such as `M:My.Namespace.Foo.get_Count` and `M:My.Namespace.Foo.set_Count(System.Int32)`. They are represented as methods, by the signature of their root method, for example `get_Count`. The backing field of an auto-property is represented by the documentation comment ID of the property, for example `P:My.Namespace.Foo.Count` (see the [Properties](#properties) section).
  * A constructor is represented by its documentation comment ID, for example `M:My.Namespace.Foo.#ctor(System.Int32)`. The implicit constructor that C# provides for a class with no constructor also has one, `M:My.Namespace.Foo.#ctor`. A constructor gives two Dafny names: a body method and a Dafny constructor (see the [Constructors](#constructors) section).
  * A parameter or a variable has no documentation comment ID. It is represented by the documentation comment ID of the method or constructor that contains it, followed by a slash `/` and its name.
  * A parameter of a lambda is represented by the documentation comment ID of the method or constructor that contains the lambda, followed by a slash `/`, the number of the lambda, a slash `/` and the name of the parameter, for example `M:My.Namespace.Foo.test(System.Int32)/2/x`. The lambdas and local functions of a method or a constructor are numbered together from 1, in the order of the source, including nested ones. The number keeps the parameters of different lambdas apart, and cannot be confused with a name, since a C# identifier cannot begin with a digit.
  * A local function is represented by the documentation comment ID of the method or constructor that contains it, followed by a slash `/`, its number, as for lambdas, a slash `/` and its name, for example `M:My.Namespace.Foo.test(System.Int32)/1/Helper`. Its parameters, local variables and type parameters are represented by the same path, followed by a slash `/` and their name, so that they are distinct from the variables of the containing member, which C# allows them to shadow (see the [Local Function Statement](#local-function-statement) section).
  * A type parameter of a class or an interface is represented by the documentation comment ID of the class or interface, followed by a slash `/` and its name.
  * A type parameter of a method is represented by the signature of the root method, followed by a slash `/` and the name of the corresponding type parameter of the root method. Dafny requires an overriding method to use the same names for its type parameters as the method it overrides, when they have bounds, and C# allows different names.
+ A hash of the prefixed identifier is created. The hash algorithm is SHA256, applied to the UTF-8 encoding of the prefixed identifier, and the hash is written in lowercase hexadecimal.
+ Only the first 16 hexadecimal characters of the hash (64 bits) are kept. This length is fixed, so the hash of an identifier doesn't depend on the other identifiers of the translation.
+ The hash is prefixed with `c_` for classes, `i_` for interfaces, `m_` for methods, `b_` for implementation methods, `f_` for fields, `k_` for constructor body methods, `n_` for Dafny constructors, `p_` for parameters, `v_` for variables, `g_` for type parameters. Traits created from class names use the `t_` prefix. The declarations that represent the static state of a class are also named after the hash of the class, with the `z_` prefix for the trait of the static state, `s_` for the function that returns it, and `a_` for the static initializer method (see the [Static Members](#static-members) section). The incoming value of a `ref` parameter uses the `o_` prefix (see the [Reference Parameters](#reference-parameters) section). Enums use the `u_` prefix (see the [Enums](#enums) section), and structures use the `x_` prefix for their datatype and `y_` for the constructor of the datatype (see the [Readonly Structures](#readonly-structures) section). A class or a structure with invariants also gets declarations named after its hash, with the `e_` prefix for the subset type of its values, `d_` for the subset type of the values that can be `null`, and `l_` for its conversion function (see the [Invariants](#invariants) section). A class with invariants over mutable state gets an axiom with the `j_` prefix, and the members that write this state a ghost variable with the `q_` prefix (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section). This is to help debugging.

For example, variable `x` in method `test(int)` in class `Foo` in namespace `My.Namespace` is `M:My.Namespace.Foo.test(System.Int32)/x` and its hash is `v_5d57c7d78a5c8281`.

When filling `IdentifiersHashTable` the library uses the hash (with its prefix) as key, and in the `CSharpIdentifier` value the `Source` member is the identifier (`x` in this example), while `FullIdentifier` is the fully prefixed one (`M:My.Namespace.Foo.test(System.Int32)/x` in this example).

If the key is already in `IdentifiersHashTable` with a different `FullIdentifier`, two different identifiers have the same hash. This is a collision, and it is not supported: an unsupported feature is added to `UnsupportedFeatureList`, with a message that names both fully prefixed identifiers and the location of the identifier being added, and the unit of code that contains the identifier is abandoned (see the [Error Recovery](#error-recovery) section). Finding the same key with the same `FullIdentifier` is not a collision.

Trait names generated from classes, and the names with the `z_`, `s_` and `a_` prefixes, are not stored in `IdentifiersHashTable`, they are internal values.

The following is informative. The names of the declarations of the framework are not stored in `IdentifiersHashTable` either, so a collision between the hash of an identifier of the compilation and the name of a declaration of the framework is not detected by the translation library. Dafny would then report a duplicate declaration. With hashes of 64 bits, this is unlikely enough to be ignored. An error reported on a trait is converted to a C# location with the token map (see the [Token Mapping](#token-mapping) section).

### Token Mapping

Each `DafnyFile` that translates a class or an interface has a `TokenMap`, so that a client can convert the position of a Dafny error to a location in the C# source. The file of an external type has an empty `TokenMap`, since it has no C# source (see the [External Types](#external-types) section), and the rules below don't apply to it.

A Dafny token is a sequence of characters emitted as one unit: an identifier (including a hashed identifier), a keyword, a literal, an operator or a punctuation character. Whitespace and line breaks are not tokens.

`TokenMap` contains exactly one `TokenMapping` for each Dafny token of `Content`, sorted by `DafnySpan.Start`. Several Dafny tokens can have the same counterpart, for example when the translation repeats a C# token. C# tokens with no Dafny counterpart, such as access modifiers, have no entry.

The counterpart of a Dafny token is determined by the first of the following rules that applies:
1. The section that specifies the translation states the counterpart of the token.
2. A hashed identifier has the C# name it comes from as its counterpart: the identifier of the declaration, or the name, including any qualifier such as a namespace, at the place where the declaration is referenced.
3. A token that is part of the translation of an entity has the counterpart given by the rules that apply to the translation of that entity.
4. A token that is literal text of the translation result, and that is written with the same text in the pattern, has the corresponding C# token as its counterpart. For example, `while`, `(`, `{`, `;` and operators written in both. If that C# token is absent, for example because a braceless statement is translated as a block, the next rule applies.
5. Otherwise, the counterpart is approximate. The `CSharpFilePath` is that of the next Dafny token of the file with a counterpart that is not approximate, and the `CSharpSpan` has a length of zero and starts where the `CSharpSpan` of that token starts. If there is no such next token, the previous Dafny token with a counterpart that is not approximate is used instead, and the `CSharpSpan` starts where the `CSharpSpan` of that token ends.

The following is informative. To report a Dafny error, the client converts the position that Dafny reports to an offset in `Content`, finds the `TokenMapping` whose `DafnySpan` contains this offset, and creates a location from its `CSharpFilePath` and `CSharpSpan`. If Dafny reports a range instead of a position, the client can merge the `CSharpSpan` of the tokens in that range that have the same `CSharpFilePath` as the token at the start of the range, from the smallest start to the largest end. Spans in different files cannot be merged. Since a translation can reorder code (see the [For Statement](#for-statement) section), the merged span can be larger than necessary. An error, or a related location, reported in the framework has no counterpart in the C# source.

### Attributes

An attribute, in an attribute list of a type, a member, an accessor, a parameter, a return value, a type parameter, a local function or a lambda, is ignored if its attribute class, as given by the semantic model, is one of the following. Its arguments are ignored too, including the `typeof` expressions they contain, and the rule on symbols with no source doesn't apply to them. An ignored attribute gives no Dafny code, and has no counterpart. Any other attribute is not supported.
+ Debugger and tooling attributes, which have no effect on what the code does: `System.Diagnostics.DebuggerDisplayAttribute`, `System.Diagnostics.DebuggerBrowsableAttribute`, `System.Diagnostics.DebuggerStepThroughAttribute`, `System.Diagnostics.DebuggerHiddenAttribute`, `System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute`, `System.ObsoleteAttribute`, `System.Diagnostics.CodeAnalysis.SuppressMessageAttribute`, `System.CodeDom.Compiler.GeneratedCodeAttribute`, `System.ComponentModel.EditorBrowsableAttribute` and `Microsoft.CodeAnalysis.EmbeddedAttribute`. A type with `EmbeddedAttribute` is not translated at all (see the [Translate](#translate-method) method).
+ Nullable analysis attributes, in the `System.Diagnostics.CodeAnalysis` namespace: `NotNullAttribute`, `NotNullWhenAttribute`, `MaybeNullAttribute`, `MaybeNullWhenAttribute`, `AllowNullAttribute`, `DisallowNullAttribute`, `MemberNotNullAttribute`, `MemberNotNullWhenAttribute`, `NotNullIfNotNullAttribute`, `DoesNotReturnAttribute` and `DoesNotReturnIfAttribute`. They give no Dafny code where they are written, but some of them, on a method, a local function or an accessor of the compilation, or on one of their parameters or return values, give contract clauses to that member (see the [Nullable Analysis Attributes](#nullable-analysis-attributes) section).
+ Caller information attributes on the parameters of a declaration, in the `System.Runtime.CompilerServices` namespace: `CallerArgumentExpressionAttribute`, `CallerMemberNameAttribute`, `CallerFilePathAttribute` and `CallerLineNumberAttribute`. In the body, such a parameter is an ordinary parameter. At a call that omits its argument, the value that C# passes is translated as specified in the [Call](#call) section.
+ Attributes read by libraries through reflection, which have no effect on the code that declares them: the attribute classes of the `System.Text.Json.Serialization`, `System.ComponentModel.DataAnnotations` and `McMaster.Extensions.CommandLineUtils` namespaces, the attribute classes of the test frameworks NUnit, MSTest and xUnit, in the `NUnit.Framework`, `Microsoft.VisualStudio.TestTools.UnitTesting` and `Xunit` namespaces, `Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzerAttribute`, `Microsoft.CodeAnalysis.CodeFixes.ExportCodeFixProviderAttribute` and `System.Composition.SharedAttribute`. Some attributes of the test frameworks change the environment that the test runner provides, such as `[SetCulture]` or `[Timeout]` of NUnit: they are ignored too, since the verification of a method assumes nothing about that environment.
+ `System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute`, on a constructor, which tells that the constructor assigns the `required` members itself (see the [Object and Collection Initializers](#object-and-collection-initializers) section).
+ `System.FlagsAttribute`, on an enum (see the [Enums](#enums) section).

The attributes that apply to an assembly or a module (`[assembly: ...]` and `[module: ...]`) are not part of a translated symbol, and are not examined.

The following is informative:
+ The attributes that change what the code does remain unsupported, such as `ConditionalAttribute`, which removes calls, `ThreadStaticAttribute`, `MethodImplAttribute`, `StructLayoutAttribute`, `FieldOffsetAttribute` and `ModuleInitializerAttribute`.
+ User code doesn't use `EmbeddedAttribute`, which exists for tools and source generators: it tells the compiler to hide a type from other assemblies. PolySharp marks all its polyfill types with it, such as the attribute classes, `IsExternalInit`, `Index` and `Range` that it adds to a netstandard2.0 compilation, but not the nested helper classes of `Index` and `Range`, nor its declaration of `EmbeddedAttribute`, which is why these count as embedded types too. A client can then list every type of such a compilation. On a target where .NET declares a polyfilled type, PolySharp adds an assembly attribute `TypeForwardedTo` instead of a type, which is not examined. Attributes are matched by the full name of their class, so a polyfill of an attribute, such as `NotNullAttribute` on netstandard2.0, is treated as the .NET attribute, and `IsExternalInit` only appears in the metadata of `init` accessors. The uses of `Index` and `Range` values in code remain subject to the [Ranges and Indices From the End](#ranges-and-indices-from-the-end) section.
+ The nullable analysis attributes that give no clause, and those on members where they give none, such as on fields and properties, are ignored. This is sound, since Dafny uses the declared types, but it can give errors that C# doesn't report. For example, after a call of a method declared in the framework whose parameter of type `object?` has the `NotNull` attribute, Dafny doesn't know that the argument is not `null`.

### Class

```text
<<modifiers>> class <<name>><<typeParameters>> : <<bases>> <<constraints>> { <<members>> }
```

*modifiers*: access modifiers, `sealed` and `partial` are ignored. `abstract` and `static` are supported, as specified below and in the [Static Members](#static-members) section. Other modifiers are unsupported.

*typeParameters* and *constraints*: see the [Type Parameters](#type-parameters) section.

*bases* can contain classes or interfaces. *bases*, including the bases of bases, must not contain the same generic class or interface more than once with different type arguments, such as `IBox<int>` and `IBox<bool>`.

A partial class is translated as specified in the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section. A class with a parameter list after its name has a primary constructor (see the [Primary Constructors](#primary-constructors) section).

Top-level statements are not supported (`TopLevelStatements`). The `Program` class that C# generates for them, including when a partial class `Program` completes it, is reported when it is listed or is a dependency, at the location of the first top-level statement of the file that contains them.

Two methods with the same signature inherited from different bases, directly or indirectly, must be the same method. For example, a class that implements two unrelated interfaces declaring a method with the same signature is not supported, even if the class has only one method implementing both. Inheriting the same method through several paths, such as two interfaces that derive from a common base interface, is supported. This is because methods are named by their signature (see [Identifiers](#identifiers)), and Dafny rejects a type that inherits two different members with the same name. Only the methods that have a Dafny declaration are compared: a method of a base without source that the framework doesn't declare, or that is not declared for an external type, such as the explicit implementation of `IReadOnlyDictionary<TKey, TValue>.Keys` in `Dictionary<TKey, TValue>`, cannot conflict.

*members* must contain only methods, fields, constructors and properties, including static ones (see the [Static Members](#static-members) section), nested types (see the [Nested Types](#nested-types) section), and, in a static class, extension blocks (see the [Extension Blocks](#extension-blocks) section). A method must have a body, unless it is abstract. Partial methods are not supported.

A base class must have source, or be a derivable class declared in the CAWD framework: the constructors of a derived class must initialize the fields of all their base classes (see the [Constructors](#constructors) section), and the framework declares the derivable classes, including the exception classes, without fields (see the [Exception Classes](#exception-classes) section).

A class is translated into two Dafny types, because a Dafny class cannot be extended, only a trait:
+ A trait, whose name is the hash of the class with the `t_` prefix. It contains the fields and methods of the class, with their bodies, and the body methods of its constructors, so that a class that derives from this class inherits them. Other types refer to the class through this trait.
+ A class, whose name is the hash of the class with the `c_` prefix. It extends only the trait, and contains only the Dafny constructors that correspond to the C# constructors. A class with no constructor has the implicit parameterless constructor that C# provides.

Both types are written in the same `DafnyFile`, whose name is based on the hash of the class with the `c_` prefix.

An abstract class is translated into the trait only, and the translation result has no `class` part. C# doesn't allow the creation of an instance of an abstract class, and Dafny rejects a class that extends a trait with a method that has no body. The name of the `DafnyFile` is still based on the hash of the class with the `c_` prefix, and this hash is stored in `IdentifiersHashTable` as for any other class, even though it is not used in the Dafny code.

Translation result:

```text
trait <<#traitName>><<typeParameters>> extends object<<bases>>
{
    <<members>>
}

class <<#name>><<typeParameters>> extends <<#traitName>><<typeArguments>>
{
    <<constructors>>
}
```

Here `<<#traitName>>` is the hash of the class with the `t_` prefix, and `<<#name>>` is the same hash with the `c_` prefix.

*typeParameters* is translated as specified in the [Type Parameters](#type-parameters) section, and is the same in both types. *typeArguments* is empty if the class is not generic. Otherwise, it is `<`, followed by the hashes of the type parameters, separated by `, `, and by `>`.

`object` makes the trait a reference type, as C# classes are.

*bases*: each base is translated to `,` followed by its type, translated as specified in the [Types](#types) section, without a `?`. This is the name of its trait (the hash of the base with the `t_` prefix for a class, and with the `i_` prefix for an interface), followed by its type arguments if it is generic. If the class has no bases, *bases* is empty and the trait extends only `object`.

*members*: each method is translated as specified in the [Method](#method) section, each field as specified in the [Fields](#fields) section, each property as specified in the [Properties](#properties) section, and each constructor gives a body method, as specified in the [Constructors](#constructors) section. Static members are translated as specified in the [Static Members](#static-members) section: static methods and static accessor methods are in the trait, while static fields and the static constructor give other declarations, written after the class in the same `DafnyFile`.

*constructors*: each constructor of the class, including the implicit one, gives a Dafny constructor, as specified in the [Constructors](#constructors) section.

Counterparts (see the [Token Mapping](#token-mapping) section): `<<#traitName>>` and the tokens of the translation result that are not part of an entity (`trait`, `extends`, `object`, `class` and braces) have the class name as their counterpart. In *bases*, the `,` has the base that follows it as its counterpart.

### Interface

```text
<<modifiers>> interface <<name>><<typeParameters>> : <<bases>> <<constraints>> { <<members>> }
```

*modifiers*: access modifiers and `partial` are ignored, others are unsupported.

*typeParameters* and *constraints*: see the [Type Parameters](#type-parameters) section.

*bases* can contain only interfaces. As for a class, they must not contain the same generic interface more than once with different type arguments.

A partial interface is translated as specified in the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section.

Two methods with the same signature inherited from different bases, directly or indirectly, must be the same method, for the reason given in the [Class](#class) section.

*members* must contain only method and property declarations, with no body. Static members are not supported in an interface.

An interface is translated into a Dafny trait, whose name is the hash of the interface with the `i_` prefix. No class is generated, since an interface cannot be instantiated.

Translation result:

```text
trait <<#name>><<typeParameters>> extends object<<bases>>
{
    <<members>>
}
```

*typeParameters* is translated as specified in the [Type Parameters](#type-parameters) section.

`object` makes the trait a reference type, as C# interfaces are.

*bases*: each base is translated to `,` followed by its type, translated as specified in the [Types](#types) section, without a `?`: the hash of the base interface with the `i_` prefix, followed by its type arguments if it is generic. If the interface has no bases, *bases* is empty and the trait extends only `object`.

*members*: each method declaration is translated as specified in the [Method](#method) section, which gives a method without a body. Each property declaration is translated as specified in the [Properties](#properties) section, which gives accessor methods without a body.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result that are not part of an entity (`trait`, `extends`, `object` and braces) have the interface name as their counterpart. In *bases*, the `,` has the base that follows it as its counterpart.

### Partial Classes and Interfaces

A class or an interface with the `partial` modifier can be declared in several parts, possibly in different C# files. The parts are obtained from the `DeclaringSyntaxReferences` property of the symbol. They are translated together, into one `DafnyFile`, as if they formed a single declaration:
+ Each part must satisfy the requirements of the [Class](#class) or [Interface](#interface) section.
+ Modifiers that C# allows on any part, such as `abstract`, are obtained from the symbol rather than from one part. For example, the class is abstract if `IsAbstract` is true.
+ *typeParameters* and *constraints* are obtained from the symbol. C# requires all parts to declare the same type parameters, and allows the constraints to be written in only one part.
+ *bases* is the union of the bases of all parts, as given by the symbol. A base listed in several parts is translated only once, and its counterpart is the place where it is first listed, in the order of the parts.
+ *members* contains the members of all parts. Their order follows the rule for the order of translation within a symbol (see the [Translate](#translate-method) method), except for field initializers, which are evaluated in the order of the parts, in `DeclaringSyntaxReferences` order, and within a part in the order of declaration (see the [Constructors](#constructors) section).
+ Tokens whose counterpart is the class or interface name have as counterpart the name in the first part, in the order of `DeclaringSyntaxReferences`.

Partial methods are still not supported.

The tokens of the resulting `DafnyFile` can have counterparts in several C# files. Each `TokenMapping` records the file of its counterpart (see the [TokenMapping Class](#tokenmapping-class)).

### Nested Types

A class, an interface, a record, an enum, a readonly structure or a delegate type can be declared in another class, record or readonly structure. A nested type is translated as a type declared in a namespace, in its own `DafnyFile`: its documentation comment ID, such as `T:My.Namespace.Outer.Inner`, already distinguishes it from other types, and Dafny has no access control that would require nesting. Declaring a nested type doesn't make it a dependency of the containing type: it is translated if it is listed, or if it is a dependency of a translated symbol (see the [Translate](#translate-method) method).

In C#, a type nested in a generic type has the type parameters of its containing types, which it can use without declaring them: in `Outer<T>.Inner<U>`, `Inner` uses `T` and `U`. Dafny types have no implicit type parameters, so the translation of a nested type declares the type parameters of its containing types, from the outermost, followed by its own: `trait t_xxx<g_yyy, g_zzz>` for `Outer<T>.Inner<U>`, where `g_yyy` is the hash of the type parameter `T` of `Outer`, with its bounds. The type `Outer<int>.Inner<bool>` is translated with all the type arguments, in the same order: `t_xxx<int32, bool>`. These type arguments are obtained from the semantic model, through the containing types of the named type symbol.

The members of a nested type can access the members of its containing types, including private ones, as C# allows: they are translated as accesses to members of other types.

Counterparts (see the [Token Mapping](#token-mapping) section): the added type parameters have the name of the nested type as their counterpart.

### Method

Three patterns are supported: declaration only, normal bodies and expression bodies, with these patterns:

```text
<<modifiers>> <<returnType>> <<name>><<typeParameters>>(<<parameters>>) <<constraints>>;
```

```text
<<modifiers>> <<returnType>> <<name>><<typeParameters>>(<<parameters>>) <<constraints>> { <<body>> }
```

```text
<<modifiers>> <<returnType>> <<name>><<typeParameters>>(<<parameters>>) <<constraints>> => <<expressionBody>>;
```

*expressionBody* is then converted to reduce to a normal body that would be this:
+ `{ return <<expressionBody>>; }` (for a method that returns a value)
+ `{ <<expressionBody>>; }` (for a method that returns `void`)

If *expressionBody* is a throw expression, of the form `throw <<exception>>`, it is converted to `{ throw <<exception>>; }` in both cases (see the [Throw Statement](#throw-statement) section). The same applies to the expression bodies of accessors and constructors, which are converted as for methods.

*modifiers*: access modifiers are ignored. The following modifiers and combinations are supported in a class, as specified in the [Virtual and Overriding Methods](#virtual-and-overriding-methods) and [Abstract Methods](#abstract-methods) sections:
+ `virtual`
+ `override`
+ `sealed override`
+ `abstract`
+ `abstract override`

In an interface, `abstract` is ignored: a method declaration in an interface is already abstract, and the modifier doesn't change its meaning. `virtual` is not supported in an interface: it requires a body, which makes the method a default interface method, and interface members must be declarations only (see the [Interface](#interface) section).

`static` is supported in a class, as specified in the [Static Members](#static-members) section, but not combined with the modifiers above. Other modifiers are unsupported. This excludes, among others, `new`.

Explicit interface implementations are not supported. *name* must be an identifier only.

Method hiding is not supported: a method must not have the same signature as a method of a base class or a base interface, unless it overrides or implements that method. This applies even when the `new` modifier is absent, since C# then only reports a warning. Because methods are named by their signature (see [Identifiers](#identifiers)), a hiding method would have the same Dafny name as the hidden one, and Dafny would treat it as an override. The methods of external types can hide other methods, since they are named differently in this case (see [Identifiers](#identifiers)).

`async` is ignored, and a task type as return type is replaced by the result type of the method, as specified in the [Asynchronous Code](#asynchronous-code) section.

*parameters* can be empty. `out`, `ref` and `in` parameters are translated as specified in the [Reference Parameters](#reference-parameters) section.

There are different translation results whether the method is only a declaration, and whether it returns a value or not.

For a method declaration, either in an interface or abstract, the result is the same as the implementation case, with `{ <<body>> }` removed.

If the method returns a value, the result is:

```text
method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<body>>
}
```

If the method doesn't return a value:

```text
method <<#name>><<typeParameters>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<body>>
}
```

*name*: the hash of the method signature, with the `m_` prefix (see the [Identifiers](#identifiers) section for the signature of a method that overrides or implements another method).

*typeParameters* and *constraints*: see the [Type Parameters](#type-parameters) section. For a method that overrides or implements another method, C# doesn't allow constraints to be written, and the type parameters inherit the constraints of the root method. The bounds are then obtained from the type parameters of the method symbol, which gives the inherited constraints, since Dafny requires an overriding method to repeat them. If the root method is a method of a type declared in the framework, the type parameters have no bounds, since the framework declares them without bounds (see the [Type Parameters](#type-parameters) section).

*returnType*: `void` gives the result without `returns`. Any other type is translated as specified in the [Types](#types) section.

*parameters*: each parameter is translated as specified in the [Parameters](#parameters) section, and parameters are separated by `, `.

*body*: each statement is translated in order, as specified in the [Statements](#statements) section.

#### Frame

Every Dafny method and constructor generated by the translation, with or without a body, has the following frame clause, written after its signature and before its body:

```text
modifies (iset o: object {:nowarn} | true)
```

The clause allows the method to modify any object. Dafny has no shorter form for this. `{:nowarn}` removes a warning about the quantifier, since warnings fail compilation by default. Dafny requires an overriding method to modify no more than the method it overrides, and a caller to be allowed to modify what the called method modifies. Giving the same clause to all methods and constructors satisfies both requirements. Methods don't need a `reads` clause: in Dafny, a method can read any object. Functions, which translate pure getters and pure methods, need one, and use `reads *` (see the [Pure Getters](#pure-getters) and [Pure Methods](#pure-methods) sections).

The following is informative. After a call, Dafny assumes that every field of every object may have changed, including the fields of `this`. This is sound, since in C# a call can modify any object it can reach, but Dafny forgets what it knew about the fields. Postconditions of the called method restore some of this knowledge. Two kinds of facts are not affected: a `const` field keeps its value (see the [Fields](#fields) section), and a value whose type cannot be `null` remains non-null, since this is part of its type.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ `method` and the tokens of the frame clause have the method name as their counterpart.
+ `returns`, `result`, `:` and the parentheses around them have the return type as their counterpart.
+ For an expression body, the braces of the body and the `return` added by the conversion have `=>` as their counterpart. The `;` has the `;` that ends the C# method as its counterpart.

#### Abstract Methods

A method with the `abstract` or `abstract override` modifiers is translated as a method declaration, without a body, in the trait of its class. It has no implementation method, since a `base` call cannot target it.

Dafny treats a trait method without a body as abstract, including when it redeclares an inherited method that has a body, as `abstract override` does. A trait that derives from it can leave the method without a body, but a class that derives from it, directly or through other traits, must provide one. C# has the same requirement for overriding methods.

#### Virtual and Overriding Methods

Dafny has no equivalent of the `base` keyword: a method that overrides another method cannot call it. For this reason, a method with the `virtual`, `override` or `sealed override` modifiers is translated into two Dafny methods:
+ A dispatcher method, whose name is the hash of the method signature with the `m_` prefix. Calls to the C# method, and overrides of the method in derived classes, use this name. Its body only calls the implementation method.
+ An implementation method, whose name is the hash of the full documentation comment ID of the method with the `b_` prefix (see the [Identifiers](#identifiers) section). It contains the translated body, and is the target of `base` calls (see the [Call](#call) section).

A method is translated this way even if no `base` call targets it, so that the translation of a class doesn't depend on its derived classes. A method with none of these modifiers is translated as specified in the [Method](#method) section, since it cannot be overridden.

If the method returns a value, the translation result is:

```text
method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    modifies (iset o: object {:nowarn} | true)
{
    result := <<#implementationName>><<typeArguments>>(<<arguments>>);
    return;
}

method <<#implementationName>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<body>>
}
```

If the method doesn't return a value:

```text
method <<#name>><<typeParameters>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<#implementationName>><<typeArguments>>(<<arguments>>);
}

method <<#implementationName>><<typeParameters>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<body>>
}
```

*name*, *typeParameters*, *returnType*, *parameters* and *body* are translated as specified in the [Method](#method) section. Both methods have the same type parameters and parameters.

*typeArguments* is empty if the method is not generic. Otherwise, it is `<`, followed by the hashes of the type parameters, separated by `, `, and by `>`.

*arguments*: the hashes of the parameters, in order, separated by `, `.

Overriding works because methods are named by their signature: the dispatcher method of an overriding method has the same name as the dispatcher method of the method it overrides, and a Dafny trait can redeclare a method of its base trait, including its body. A call through a base type therefore reaches the dispatcher method of the most derived class, as in C#.

Counterparts (see the [Token Mapping](#token-mapping) section): all the tokens of the dispatcher method, and the tokens of the implementation method outside *parameters*, *returnType* and *body*, have the method name as their counterpart. Verification errors in the body are reported in the implementation method, which is mapped to the C# body as specified for the other methods.

The following is informative. The call from the dispatcher method to the implementation method is part of any recursion that goes through a virtual call, for example an overriding method that calls the same method on another object of the base type. If Dafny cannot prove that this recursion terminates, it can report the error on that call, so the error is reported on the C# method name rather than on the recursive call.

#### Methods With Different Nullable Annotations

C# allows a method to override or implement a method whose parameter or return types differ in their nullable annotations, such as `GetHashCode(string)` implementing `IEqualityComparer<string?>.GetHashCode([DisallowNull] string? obj)`, or `string Format(string? text)` implementing `string? Format(string? text)`. Dafny requires a method that implements a trait method to have the same types. All the declarations of a method have the types of its first declaration: the method that it overrides or implements, the method that the computation of its root method follows (see the [Identifiers](#identifiers) section), constructed with the type arguments of its type, then the method that this one overrides or implements, and so on until a method that overrides and implements none. A method with several first declarations keeps its own types. A method of the compilation whose translated parameter or return types differ from those of its first declaration is therefore translated into two Dafny methods, as a virtual method:
+ A dispatcher method, whose name is the hash of the signature of its root method with the `m_` prefix, with the parameter and return types of the first declaration. It calls the implementation method with its arguments, and returns its result.
+ An implementation method, whose name is the hash of the full documentation comment ID of the method with the `b_` prefix, with the types of the C# method and its translated body.

If the C# return type of the method is a reference type declared not to be `null`, while that of the first declaration can be, the dispatcher method has the clause `ensures result != null`, or `ensures result.Normal? ==> (result.value != null)` if the method can throw, and a dispatcher function has the clause `ensures <<#name>>() != null`. The implementation method doesn't need the clause, since its return type cannot be `null`. For example, with `public override string ToString()`, `string s = target.ToString();` is verified, although `object.ToString()` returns `string?`. Generated declarations have the same clause (see the Contract Clauses section of the CAWD Framework specification).

Dafny checks the conversions between the two sets of types: an argument of a type that can be `null` passed to a parameter that cannot, and a return value that can be `null` returned through a type that cannot, are verification errors unless Dafny proves that the value is not `null`. They correspond to the nullability warnings CS8767 and CS8766 of C#. A parameter of the overridden or implemented method with the `System.Diagnostics.CodeAnalysis.DisallowNullAttribute` attribute is assumed not to be `null`, with `assume {:axiom} <<#parameter>> != null;` at the beginning of the dispatcher, since a type parameter of a generic interface, such as `T` in `IEqualityComparer<T>`, cannot state it: the translation trusts the attribute, as it trusts the declarations of the framework. If the method can throw and returns a value, the dispatcher converts the value of a normal outcome: `var h_1 := <<call>>; result := if h_1.Thrown? then Thrown(h_1.exception) else Normal(h_1.value);`.

The accessors of a property follow the same rules, with the names of accessor methods (see the [Accessor Methods](#accessor-methods) section): a `set` accessor, and a `get` accessor that is not a pure getter, get a dispatcher method. A pure getter that is neither `virtual`, `override` nor `sealed override` gets a dispatcher function, with the type of the overridden or implemented getter and the `reads *` clause, whose body is `<<#implementationName>>()`, and an implementation function, with the type of the property and the expression of the getter (see the [Pure Getters](#pure-getters) section). A read or an assignment of the property through the class or the structure that declares it calls the implementation method or function.

A call of the method through the class or the structure that declares it calls the implementation method, with the types of the C# method, unless the method is `virtual`, `override` or `sealed override`, in which case it calls the dispatcher method, as specified in the [Virtual and Overriding Methods](#virtual-and-overriding-methods) section. A call through the overridden or implemented method calls the dispatcher method.

The following are not supported (`NullableAnnotationConversion`):
+ Types that differ in the nullable annotations of their type arguments or elements, such as `List<string>` and `List<string?>`, which no conversion relates, since Dafny type parameters are invariant.
+ A method or an accessor with differing types that is abstract, or that has `ref` or `out` parameters or contracts, including the clauses given by nullable analysis attributes, since the dispatcher cannot restate them with the types of the overridden or implemented method.
+ An `init` accessor with differing types, which has no method (see the [Auto-Properties](#auto-properties) section), and a `virtual`, `override` or `sealed override` pure getter with differing types, whose functions are in each Dafny class.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the dispatcher method have the name of the C# method as their counterpart, except its parameters and return type, which have those of the C# method.

#### Pure Methods

Dafny doesn't allow a method call in an expression that is not in a statement, such as a precondition or a postcondition (see the [Conditions](#conditions) section). For this reason, some methods, called pure methods, are translated to Dafny functions rather than methods, as pure getters are (see the [Pure Getters](#pure-getters) section). The function has the expression of the method as its body: it is transparent, and a condition that calls it gives Dafny its meaning. Pure methods compose: a pure method can call other pure methods, including itself.

A method is pure-eligible if all the following hold:
+ It is an ordinary method of a class or a readonly structure of the compilation, including an extension method and a method of an extension block, which is translated as its implementation method, a static method (see the [Extension Blocks](#extension-blocks) section). Accessors, which follow the [Pure Getters](#pure-getters) section, constructors, operators, conversions and local functions are not pure methods.
+ It is static, or it is neither `virtual`, `override`, `sealed override` nor `abstract`, is not declared in an interface, and is its own root method (see the [Identifiers](#identifiers) section), which excludes a method that implements an interface method.
+ It is neither generated nor unverified (see the [Generated Code](#generated-code) and [Unverified Code](#unverified-code) sections), since its body is not translated.
+ It returns a value, is not `async`, and doesn't return a task type (see the [Asynchronous Code](#asynchronous-code) section).
+ It has no `out` or `ref` parameter. An `in` or `ref readonly` parameter is a parameter without modifier (see the [In Parameters](#in-parameters) section).
+ It has an expression body, or a body that contains only a `return` statement with a value, which function guards can precede, and that expression, and the expressions of the guards, have no part that would be hoisted in a statement (see the [Call Hoisting](#call-hoisting) section): no call, no creation, no throw expression, no `switch` expression and no pattern variable, except the throw expressions of the [Function Guards](#function-guards) section, reads of pure getters, calls of framework functions and calls of pure methods, which are translated to function calls.

Whether a method is pure is decided from its own declaration, never from the code that uses it, so that the translation of a class doesn't depend on other classes. The calls of other methods of the compilation are decided over the call graph: a set of methods that call each other, directly or indirectly, are pure methods if none of them has another reason not to be pure-eligible. A pure-eligible method is a pure method, and a method that is not pure-eligible is translated to a method, as specified in the [Method](#method) section.

A pure method is translated to a function, with the parameters of the method, and the `reads *` clause, as for a pure getter:

```text
function <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>
    reads *
{
    <<guards>>
    <<expression>>
}
```

Here *name*, *typeParameters*, *parameters* and *returnType* are translated as for the method (see the [Method](#method) section), *guards* are the assertions of the function guards, if any (see the [Function Guards](#function-guards) section), and *expression* is the expression of the method, translated as specified in the [Expressions](#expressions) section. A static pure method gives a `static function`, in the trait of its class or in the datatype of its structure (see the [Static Methods](#static-methods) section). An instance pure method gives a function in the trait of its class or in the datatype of its structure, where `this` is translated as in the other members of the type.

A pure method is state-free if its expression, the expressions of its function guards, and the conditions of its preconditions and postconditions, satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), where `this`, the parameters of the method, the parameters of an extension block and the return value of a postcondition are allowed as parameters are, and where the calls of state-free pure methods are allowed. The conditions are included because the `requires` and `ensures` clauses of a function without the `reads *` clause cannot read mutable state either: Dafny rejects a call of a function that reads mutable state there with the error `insufficient reads clause to invoke function`. As for pure-eligibility, this is decided over the call graph: a set of methods that call each other are state-free if none of them reads mutable state otherwise. A state-free pure method reads only `const` fields, and is translated without the `reads *` clause, so that a lambda can call it.

A pure method has no frame clause, and cannot throw (see the [Throwing Methods](#throwing-methods) section). Its contracts give `requires` and `ensures` clauses, as for a pure getter (see the [Contracts of Pure Getters](#contracts-of-pure-getters) section): each precondition gives a `requires` clause, written before `reads *`, and each postcondition an `ensures` clause, written after it, with the result named `result` if the method has postconditions, and `old <<operand>>` translated to `<<operand>>`.

A call of a pure method is an expression, as a call of a framework function (see the [Framework Function Call](#framework-function-call) section): it has the patterns and translation results of the [Call](#call) section, or of the [Static Methods](#static-methods) section for a static method, and it is translated in place wherever it is, including in a condition of a contract, and is not hoisted. A pure method can read fields, so its calls follow the rule for field accesses in the [Order of Evaluation](#order-of-evaluation) section. A lambda can call a state-free pure method, and the method group of a state-free pure method that is not generic can be converted to a `Func` type, as the method group of a framework function (see the [Function Types](#function-types) section).

When a condition calls a method of the compilation that is not a pure method, or a lambda calls a method that is not a state-free pure method, the message of the unsupported feature (`ConditionNeedsHoisting` or `LambdaWithState`) names the method and the first reason found, in the order of the rules above, such as `it is virtual`, `it has an out or ref parameter`, `its body is not an expression or a return statement, which only argument guards can precede`, `its expression contains <<part>>`, where *part* is the first part of the expression that would be hoisted, or, for a lambda, `it reads mutable state in <<part>>` or `its contract reads mutable state in <<part>>`, where *part* is the first part of the expression, or of a condition of the contract, that reads mutable state.

The following is informative:
+ A method that checks its arguments before its `return` statement can be a pure method (see the [Function Guards](#function-guards) section). A method that needs other statements can call a private pure method, and conditions call other pure methods, which can call the private one: a condition names only members visible to the callers of its method, but what these members call can be private. A method with a loop can be rewritten as a recursive pure method.
+ No `decreases` clause is generated. The default `decreases` clause of a Dafny function is its `reads` clause, then its parameters, in order. A recursive pure method terminates in Dafny if its first parameter is a counter that decreases at each recursive call and stops the recursion at zero, such as `remaining <= 0 || (... && IsValid(remaining - 1, ...))`, with the length of a string or a span as its first value. This also holds for methods that call each other, and with or without `reads *`. Otherwise, Dafny reports that it cannot prove termination at the recursive call, for example for an index that increases, or a span sliced at each call.
+ A Dafny function cannot allocate: a method whose expression creates an object, such as a `new` expression, a `with` expression on a record class, or a collection expression that creates an array or a `List<T>`, is not pure-eligible. The result of a pure method is a value, a string computed by framework functions, or an object that already exists. A condition that needs objects can use objects created before the call.
+ A pure method that reads a field of an object that can be `null`, or performs an operation that can overflow, is checked by Dafny as any expression, as a pure getter is: such an error is reported in the method.
+ Unlike pure getters, virtual and abstract methods are not pure methods: all their overrides would have to be pure-eligible, and an override that is not would be unsupported, while overrides of a method commonly have statements. A future version can allow it for a closed hierarchy, whose derived types are all known: the function would be declared without body in the trait, and implemented by each override, if all of them are pure-eligible.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the function outside *typeParameters*, *parameters*, *returnType*, *guards* and *expression*, including `reads *`, have the method name as their counterpart.

#### Function Guards

A pure method and a pure getter can check their arguments. A function guard is one of the following statements, before the `return` statement of the body:
+ A call of a throw helper of the [Argument Guards](#argument-guards) section, including a guard polyfill. It is translated as in the body of a method, to `assert <<condition>>;`, or to nothing if the condition always holds.
+ An `if` statement without `else`, whose branch is a `throw` statement with an exception that derives from `System.ArgumentException`, alone or as the only statement of a block. It is translated to `assert !(<<condition>>);`, or to nothing if it compares with `null` a parameter whose type cannot be `null`, as specified in the [Argument Guards](#argument-guards) section.

The expression of the function, and the expressions of its guards, can also contain a throw expression whose exception derives from `System.ArgumentException`, outside of a lambda, with the following translation results:

| C# expression | Translation result |
| ------------- | ------------------ |
| `<<left>> ?? throw <<exception>>` | `(assert <<left>> != null; <<left>>)`, `(assert <<left>>.HasValue?; <<left>>.Value)` for a nullable value type, or *left* if its type cannot be `null` |
| `<<condition>> ? <<value>> : throw <<exception>>` | `(assert <<condition>>; <<value>>)` |
| `<<condition>> ? throw <<exception>> : <<value>>` | `(assert !(<<condition>>); <<value>>)` |

The exception is not evaluated, as in the [Throw Statement](#throw-statement) section, so its creation doesn't prevent the member from being pure-eligible. The expressions of the guards that are evaluated, which are the values that the assertion of a throw helper contains and the condition of an `if` statement, follow the same rules as the expression of the function: a guard that calls a method that is not a pure method prevents the member from being pure-eligible, and a guard that reads mutable state prevents it from being state-free. Any other statement, or another exception such as `System.InvalidOperationException`, prevents the member from being pure-eligible.

The following is informative. Dafny proves the assertions from the preconditions of the member, however they are written: the guard doesn't have to match a precondition. If a precondition is missing, the error is reported in the member, on the guard, and not where the member is called. The assertion has no effect on the value of the function, so the callers know the result of a member with guards as that of any other pure method or pure getter.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added for an `if` statement or a throw expression, including the parentheses, have the `throw` keyword as their counterpart, and the `;` of the assertion of an `if` statement has the `;` of the `throw` statement.

### Fields

```text
<<modifiers>> <<type>> <<declarators>>;
```

*modifiers*: access modifiers and `new` are ignored. `readonly` is supported, as specified below, and `static` and `const` as specified in the [Static Members](#static-members) section. Other modifiers are unsupported. `required` is ignored, with the consequences given in the [Object and Collection Initializers](#object-and-collection-initializers) section. This excludes, among others, `volatile`. Since a field is named after its full documentation comment ID, a field that hides a field of a base class has a different Dafny name, and `new` makes no difference.

*type* is translated as specified in the [Types](#types) section.

*declarators*: each declarator, of the form `<<name>> = <<initializer>>` or `<<name>>`, gives one field in the trait of the class:

```text
var <<#name>>: <<type>>
```

If the field is `readonly`:

```text
const <<#name>>: <<type>>
```

Here `<<#name>>` is the hash of the field, with the `f_` prefix. *initializer* is not part of the field: it is evaluated by the constructors (see the [Constructors](#constructors) section).

A `readonly` field is translated to a Dafny `const` field because its value remains known after a call (see the [Frame](#frame) section). C# allows a `readonly` field to be assigned only in constructors, and Dafny allows a `const` field to be assigned only once, in the first phase of a Dafny constructor. For this reason, a `readonly` field must get its value as specified in the [Constructors](#constructors) section, and an assignment of a `readonly` field elsewhere is not supported.

The default value of a field is the value it has in C# before any initializer or constructor runs:

| Field type | Default value |
| ---------- | ------------- |
| An integer type, `char` or an enum | `0` |
| `bool` | `false` |
| A type that can be `null` | `null` |
| A nullable value type | `NoValue` (see the [Nullable Value Types](#nullable-value-types) section) |
| A tuple type | The tuple of the default values of its elements, if they all have one |
| A readonly structure | Its default value, if it has one (see the [Structure Constructors](#structure-constructors) section) |

A field of a type that cannot be `null`, or of a type parameter type, has no default value in Dafny: it must be assigned in the first phase of every Dafny constructor (see the [Constructors](#constructors) section). In exchange, Dafny knows that such a field is never `null`, even after a call.

Counterparts (see the [Token Mapping](#token-mapping) section): `var` or `const`, and `:`, have the field name as their counterpart.

### Constructors

Two patterns are supported, normal bodies and expression bodies:

```text
<<modifiers>> <<name>>(<<parameters>>) : <<initializer>> { <<body>> }
```

```text
<<modifiers>> <<name>>(<<parameters>>) : <<initializer>> => <<expressionBody>>;
```

*expressionBody* is converted to the normal body `{ <<expressionBody>>; }`.

*modifiers*: access modifiers are ignored, others are unsupported. A static constructor is translated as specified in the [Static Initialization](#static-initialization) section, not as specified here.

*parameters*: translated as for a method (see the [Parameters](#parameters) section). The hash of a parameter is based on the documentation comment ID of the constructor.

*initializer*: empty, `base(<<arguments>>)` or `this(<<arguments>>)`, which calls another constructor of the same class (see the [Constructor Chain](#constructor-chain) section). An empty *initializer* is equivalent to `base()` if the class has a base class with source, and means that no other constructor is called otherwise. If the base class is a class declared in the framework, *initializer* calls no constructor with source: the framework constructor that it calls is represented by its clauses, and its arguments are ignored, except those that these clauses use (see the [Exception Classes](#exception-classes) section). *arguments* is translated as the arguments of a call (see the [Call](#call) section).

A class with no constructor has the implicit parameterless constructor that C# provides. It is translated as a constructor with empty *parameters*, *initializer* and *body*.

#### Two Phases

A Dafny constructor has two phases, separated by the `new;` statement. In the first phase, every field of the object must be assigned, including inherited fields, and `this` cannot be used otherwise: no method of the object can be called, and no field of the object can be read. In the second phase, the object can be used as in a method.

A C# constructor, on the other hand, can use `this` from the beginning, while its fields have their default values, and runs in this order: the field initializers of its class, the constructor of its base class (recursively, with its own field initializers), then its body.

To reconcile both, each C# constructor is translated into two Dafny members:
+ A body method, in the trait of the class, whose name is the hash of the constructor with the `k_` prefix. It contains the body of the constructor, except the statements moved to the first phase (see below). It is in the trait so that the Dafny constructors of derived classes can call it. An abstract class has body methods too.
+ A Dafny constructor, in the class (unless the class is abstract), whose name is the hash of the constructor with the `n_` prefix. It runs the first phase for the class and all its base classes, then calls the body methods.

Constructors cannot throw: a body method has no `Outcome` return value, and an exception that would leave it is translated to `assert false;` (see the [Exception Exits](#exception-exits) section). Dafny must therefore prove that no `throw` statement of the body is reached, and that no call of a method that can throw returns an exception, unless a `try` statement of the body handles it. As a consequence, creations never throw.

The preconditions and postconditions of the constructor give clauses to both members (see the [Contracts of Constructors](#contracts-of-constructors) section). The translation results below show them without clauses.

Body method translation result:

```text
method <<#bodyName>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<remainingBody>>
}
```

Dafny constructor translation result:

```text
constructor <<#constructorName>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<defaults>>
    <<initialization>>
    new;
    <<bodyCalls>>
}
```

#### Constructor Chain

The entities of the translation results use the constructor chain: K0 is the translated constructor, of class C0. K1 is the constructor that K0 calls with its *initializer*, of class C1, and so on, up to Kn, the constructor of class Cn whose *initializer* calls no constructor with source. With `base(<<arguments>>)`, K(i+1) is a constructor of the base class of Ci. With `this(<<arguments>>)`, K(i+1) is another constructor of the same class, and C(i+1) is Ci: several constructors of the chain can belong to the same class. C# doesn't allow a cycle of `this` initializers.

As in C#, the field initializers of a class are evaluated only once, by the constructor of that class whose *initializer* is not `this(<<arguments>>)`: a constructor that calls another constructor of its class with `this` doesn't evaluate them.

#### Phase One Assignments

The leading statements of a constructor body are the longest sequence of statements, at the beginning of the body, that have the form `<<field>> = <<value>>;` or `this.<<field>> = <<value>>;`, where *field* is a field of the class or of a base class, and *value* doesn't use `this`, explicitly or implicitly, and contains no call. *value* can contain creations. *field* can also be an auto-property whose set accessor, if any, is neither `virtual`, `abstract` nor `override`: the assignment then assigns its backing field, which is equivalent since the accessor does nothing else (see the [Properties](#properties) section).

The leading statements can also contain argument guards, before, between or after the assignments. An argument guard is one of the following statements, if it doesn't use `this`, explicitly or implicitly, except in parts that have a constant value, such as `nameof(Size)`:
+ A call of a throw helper of the [Argument Guards](#argument-guards) section, including a guard polyfill.
+ An `if` statement without `else`, whose branch is a `throw` statement with an exception, alone or as the only statement of a block, such as `if (!IsValid(year, month, day)) throw new ArgumentOutOfRangeException(nameof(day));`. Its condition can contain calls.

A field is a phase one field if it is `readonly`, or if it has no default value (see the [Fields](#fields) section). The phase one assignments of a constructor are its leading statements that assign a phase one field. They are moved from the body of the constructor to the first phase of the Dafny constructor, in their order, with the argument guards of the leading statements, so that the first phase evaluates them in the order of the C# code. The other leading statements stay in the body.

For every constructor chain:
+ Each field that has no default value must be assigned in the first phase, by its initializer or by a phase one assignment, unless it is a `required` member (see the [Object and Collection Initializers](#object-and-collection-initializers) section).
+ Each `readonly` field must be assigned at most once in the first phase: it must not have both an initializer and a phase one assignment, nor several phase one assignments. A `readonly` field with neither gets its default value, and a `readonly` field with no default value must be assigned.
+ A `readonly` field must not be assigned in the remaining body of a constructor.

#### Entities

*parameters*: the parameters of K0, translated as for a method.

*remainingBody*: the body of the constructor, without its phase one assignments, translated as the body of a method (see the [Statements](#statements) section).

*defaults*: for each field of the classes of the chain, once for each class, that has a default value and is not `readonly`, the statement `<<#field>> := <<default>>;`, where `<<#field>>` is the hash of the field and *default* its default value.

*initialization*: the following statements, in this order:
1. For each i from 0 to n:
   + If the *initializer* of Ki is not `this(<<arguments>>)`, for each field of Ci that has an initializer, in the order of declaration, the statement `<<#field>> := <<initializer>>;`, and for a `readonly` field of Ci with no initializer and no phase one assignment in the constructors of Ci in the chain, the statement `<<#field>> := <<default>>;`.
   + If i is less than n, for each parameter of K(i+1), the statement `var <<#parameter>>: <<type>> := <<argument>>;`, where *argument* is the corresponding argument of the *initializer* of Ki. The hash of the parameter is that of K(i+1), so that the phase one assignments and the body call of K(i+1) can use it unchanged.
   + If i is n, and the *initializer* of Kn calls a framework constructor with clauses, the statements of the arguments that these clauses use (see the [Exception Classes](#exception-classes) section).
2. For each i from n down to 0, the phase one assignments and the argument guards of Ki, in their order. A phase one assignment is translated as an expression statement (see the [Expression Statement](#expression-statement) section), and an argument guard as a statement of a constructor body (see the [Argument Guards](#argument-guards) and [If Statement](#if-statement) sections): the `assert` of a throw helper, or an `if` statement whose `throw` statement is an exception exit, `assert false;`, since a constructor cannot throw.

*bodyCalls*: if the *initializer* of Kn calls a framework constructor with clauses, the call of its redeclaration (see the [Exception Classes](#exception-classes) section), then, for each i from n down to 0, the statement `this.<<#bodyName>>(<<arguments>>);`, where `<<#bodyName>>` is the name of the body method of Ki, and *arguments* contains the hashes of the parameters of Ki, separated by `, `.

Initializers, arguments and values can contain creations and field reads of other objects, which are hoisted into temporary variables (see the [Call Hoisting](#call-hoisting) section). This is allowed in the first phase, since it doesn't use `this`. The calls and creations of field initializers and of phase one assignments are hoisted even in a direct position, since Dafny doesn't allow the result of a method call to be assigned to a field before `new;`. The arguments of an *initializer* are hoisted as the arguments of a call.

The following is informative. Dafny accepts an argument guard in the first phase, since it doesn't use `this`. After it, Dafny knows that its condition holds, so that the values of the following phase one assignments can rely on it. Dafny must prove that the guard doesn't fail, which usually follows from a precondition of the constructor that states its condition.

The following is informative. The translation keeps the C# order of evaluation, except for phase one assignments of derived classes, which run before the bodies of the constructors of base classes instead of after. The difference is visible only if a base constructor reads such a field, for example through a virtual method, before the derived constructor assigns it: in C#, it would read the default value, or `null` for a field that cannot be `null`.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ The tokens of the Dafny constructor and of the body method outside entities, including `new;`, have the constructor name as their counterpart, or the class name for an implicit constructor.
+ Each statement of *defaults* has the name of the field in its declaration as its counterpart.
+ Each statement for an initializer has the initializer as its counterpart, except for the translated initializer itself, which follows the usual rules. The same applies to each statement for an argument, with the argument.
+ Each statement of *bodyCalls* has the constructor name of Ki as its counterpart for i = 0, and the `base` or `this` keyword of the *initializer* of K(i-1) otherwise.

#### Phase One Facts

The body method of a constructor doesn't see the first phase, which is in the Dafny constructors: without help, Dafny would know nothing, in the body method, of the values assigned there. For this reason, the body method of a constructor K of class C gets a `requires` clause for each phase one fact of K, after the clauses of its preconditions (see the [Contracts of Constructors](#contracts-of-constructors) section), even if K has no contract:

```text
    requires this.<<#field>> == <<value>>
```

If the *initializer* of K calls a framework constructor with clauses, the body method of K also gets the `requires` clauses of its base facts, after those of its phase one facts (see the [Exception Classes](#exception-classes) section).

The phase one facts of K are the following assignments, when the field is `readonly`, and is therefore a `const` field, when it is not the backing field of a property with a normalizing `init` accessor (see the [Properties](#properties) section), nor a member that an object initializer of the compilations gives to an initializer constructor, which assigns it another value (see the [Object and Collection Initializers](#object-and-collection-initializers) section), when *value* is a constant (see the [Constants](#constants) section) or a parameter of K, with the implicit conversion that C# applies, if any, and when Dafny can compare values of the type of the field with `==`, which excludes `Func` types, and tuples and structures that contain them (see the [Function Types](#function-types) section):
+ The phase one assignments of K, `<<field>> = <<value>>;`.
+ If the *initializer* of K is not `this(<<arguments>>)`, the initializers of the `readonly` fields of C, including the backing fields of its auto-properties, `<<field>> = <<value>>`.
+ If K is a primary constructor, the assignments of the fields of its captured parameters (see the [Primary Constructors](#primary-constructors) section).

`<<#field>>` is the hash of the field, and *value* is translated as in the first phase.

The following is informative:
+ A fact holds at each body call of K, in every constructor chain that contains K: a `const` field keeps its value across calls (see the [Frame](#frame) section), and so do a constant and a parameter. For this reason, the facts are limited to `readonly` fields, since the body calls that precede the one of K can modify any other field, and to constants and parameters, since another value, such as `count + 1`, could have changed, or could overflow in the `requires` clause.
+ A `readonly` field that gets its default value is not a fact, since another constructor of the same chain can assign it.
+ With the facts, the remaining body and the postconditions of K can rely on the values assigned in the first phase, for example `Name == name` for a get-only auto-property `Name` assigned from the parameter `name`.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of a fact, outside the translated value, have the name of the field in the assignment or in the declaration of the field as their counterpart, or the name of the parameter for a captured parameter.

#### Primary Constructors

```text
<<modifiers>> class <<name>><<typeParameters>>(<<parameters>>) : <<baseClass>>(<<baseArguments>>), <<interfaces>> <<constraints>> { <<members>> }
```

A class that is not a record can declare a primary constructor, with a parameter list after its name. Records are translated as specified in the [Records](#records) section, where a positional parameter whose property the record declares follows the rules of this section (see the [Redeclared Positional Properties](#redeclared-positional-properties) section). The primary constructor is translated as a constructor with *parameters*, the *initializer* `base(<<baseArguments>>)`, or an empty *initializer* if the base class has no argument list, and an empty body. *parameters* follow the rules of the [Parameters](#parameters) section, and must have no modifier. As C# requires, the other constructors of the class call the primary constructor with `this(<<arguments>>)`, directly or through other constructors (see the [Constructor Chain](#constructor-chain) section).

In C#, the parameters of a primary constructor are in scope in the whole declaration of the class. A parameter must not be the target of an assignment, an increment or a decrement, nor the argument of an `out` or `ref` parameter, anywhere in the class: otherwise the class is not supported. The uses of a parameter are translated as follows:
+ In *baseArguments* and in the initializers of fields and properties, which C# evaluates during the primary constructor, a parameter is translated as a parameter of the constructor.
+ Anywhere else, such as in a method, an accessor, another constructor or a lambda, the parameter is captured. A captured parameter gives a `const` field in the trait of the class, `const <<#field>>: <<type>>`, where `<<#field>>` is the hash of the parameter, with the `f_` prefix, and *type* its type, or `BoundedSeq<<<elementType>>>` for a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section). The field is assigned from the parameter in the first phase of the primary constructor, before the initializers of the fields of the class: `<<#field>> := <<#parameter>>;`. Each use of the parameter outside the initializers is translated as an access to this field, `this.<<#field>>`.

The following is informative. A parameter that is never assigned has the same value in every member, which is the value of a `readonly` field. As a `const` field, it keeps its value across calls (see the [Frame](#frame) section).

A readonly structure can declare a primary constructor in the same way. A captured parameter then gives a field of the datatype, after the fields of the structure (see the [Readonly Structures](#readonly-structures) section), assigned from the parameter by the static method of the primary constructor. A readonly record structure with positional parameters is translated as specified in the [Readonly Structures](#readonly-structures) section, since its parameters are properties.

Counterparts (see the [Token Mapping](#token-mapping) section): the declaration of the field of a captured parameter, and its assignment in the first phase, have the name of the parameter in the parameter list as their counterpart. Each access to the field has the use of the parameter as its counterpart.

### Properties

```text
<<modifiers>> <<type>> <<name>> { <<accessors>> } = <<initializer>>;
```

```text
<<modifiers>> <<type>> <<name>> => <<expressionBody>>;
```

The second pattern is equivalent to `<<modifiers>> <<type>> <<name>> { get => <<expressionBody>>; }`.

*modifiers*: as for a method (see the [Method](#method) section), with the same rules for `virtual`, `override`, `sealed override`, `abstract` and `abstract override`, which apply to the accessors. `static` is supported as specified in the [Static Members](#static-members) section. `required` is ignored, as for a field (see the [Fields](#fields) section).

*name* must be an identifier only: indexers and explicit interface implementations are not supported.

*accessors* contains a `get` accessor, a `set` or `init` accessor, or both. Each accessor has the form `<<accessorModifiers>> <<keyword>>;`, `<<accessorModifiers>> <<keyword>> { <<body>> }` or `<<accessorModifiers>> <<keyword>> => <<expressionBody>>;`, where *keyword* is `get`, `set` or `init`, and *accessorModifiers* can contain only access modifiers, which are ignored. An `init` accessor is supported only in an auto-property, where it has no body or is a normalizing `init` accessor (see below).

A property is an auto-property if it is in a class, is not abstract, and none of its accessors has a body, except a normalizing `init` accessor. Otherwise, all its accessors must have a body, unless the property is abstract or is declared in an interface, in which case none has a body. A property that mixes both kinds of accessors in another way, such as with the `field` keyword in a `get` or `set` accessor, is not supported.

A normalizing `init` accessor has one of the forms `init => field = <<normalization>>;` and `init { field = <<normalization>>; }`, where `field` is the keyword of the backing field, in a property whose `get` accessor has no body. *normalization* is an expression that satisfies the rules of the computed expression of a lambda whose only parameter is `value` (see the [Lambda Expression](#lambda-expression) section), such as `value.IsDefault ? [] : value`: it reads no mutable state, and doesn't use `this`. The property is an auto-property, whose backing field gets the normalized value wherever the accessor is used (see the [Auto-Properties](#auto-properties) section).

*initializer* must be empty, except for an auto-property, where it is evaluated by the constructors as the initializer of the backing field (see the [Constructors](#constructors) section).

#### Accessor Methods

Each `get` and `set` accessor is translated to a method, named after the signature of its root method (see the [Identifiers](#identifiers) section), as if it were declared as follows, with the modifiers of the property:
+ A `get` accessor is a method with no parameter that returns *type*.
+ A `set` accessor is a method that returns `void`, with one parameter of type *type*, named `value` as in C#. The hash of this parameter is based on the documentation comment ID of the accessor.

The methods are translated as specified in the [Method](#method) section, including the [Abstract Methods](#abstract-methods) and [Virtual and Overriding Methods](#virtual-and-overriding-methods) sections, except for pure getters, which are translated to functions (see the [Pure Getters](#pure-getters) section). Their bodies are those of the accessors. An expression body of a `get` accessor is converted as for a method that returns a value, and an expression body of a `set` accessor as for a method that returns `void`. An `init` accessor is translated as specified in the [Auto-Properties](#auto-properties) section.

The contracts of an accessor are the tags of the property that apply to it (see the [Contracts](#contracts) section). They give the clauses of its method, as for any method, or of its function for a pure getter (see the [Contracts of Pure Getters](#contracts-of-pure-getters) section).

#### Auto-Properties

An auto-property has a backing field in the trait of its class, whose name is the hash of the documentation comment ID of the property with the `f_` prefix. The backing field follows the rules of the [Fields](#fields) section, including default values. It is `readonly` if the property has no `set` accessor, that is, if it has only a `get` accessor or a `get` and an `init` accessor. It is then translated to a `const` field, and can be assigned only in the first phase of a constructor.

The accessors of an auto-property are given the following bodies, where `<<#field>>` is the name of the backing field:
+ `get`: `result := <<#field>>; return;`
+ `set`: `<<#field>> := <<#value>>;`, where `<<#value>>` is the hash of the `value` parameter.

An `init` accessor gets no method. It can only be used in a constructor, where its assignment is a phase one assignment of the backing field (see the [Constructors](#constructors) section), in an object initializer, where its value is given to an initializer constructor (see the [Object and Collection Initializers](#object-and-collection-initializers) section), and in a `with` expression (see the [With Expression](#with-expression) section). Its preconditions are checked at each of these assignments, as are those of a `set` accessor at an assignment that assigns the backing field directly (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section).

The `set` accessor of an auto-property of the guarded state of a class with mutable invariants (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section) gets no method either: each assignment of the property assigns its backing field directly.

For a normalizing `init` accessor (see the [Properties](#properties) section), each of these assignments assigns the backing field the translation of *normalization*, in which `value` is translated to the translated value of the assignment, or to the parameter of the member in an initializer constructor, instead of that value. If the translated value is a call or a creation, it is first evaluated into a temporary variable (see the [Temporary Variables](#temporary-variables) section), which then replaces it. The preconditions of the accessor are checked on the value before normalization, since C# checks them when the accessor is called. The tokens of the translated *normalization* follow the usual rules, and keep their counterparts in the accessor.

A `get`-only auto-property can be assigned only in constructors. Such an assignment assigns the backing field, as in C#, and must be a phase one assignment.

An overriding auto-property has its own backing field, as in C#, since the field is named after the overriding property.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of an accessor method outside its body and parameters have the property name as their counterpart. The declaration of the backing field has the property name as its counterpart. The tokens of the bodies given to the accessors of an auto-property have the `get` or `set` keyword as their counterpart.

#### Pure Getters

Dafny doesn't allow a method call in an expression that is not in a statement, such as a precondition or a postcondition (see the [Contracts](#contracts) section). For this reason, some `get` accessors, called pure getters, are translated to Dafny functions rather than methods. A function call is an expression: it can be used in contracts, and in code without being hoisted.

A `get` accessor is pure-eligible if one of the following holds:
+ It belongs to an auto-property.
+ It has an expression body, or a body that contains only a `return` statement with a value, which function guards can precede, and that expression, and the expressions of the guards, have no part that would be hoisted in a statement (see the [Call Hoisting](#call-hoisting) section): no call, no creation, no throw expression, no `switch` expression and no pattern variable, except the throw expressions of the [Function Guards](#function-guards) section, reads of pure getters and calls of framework functions, which are translated to function calls. A getter whose expression reads itself, directly or indirectly, is pure-eligible if its expression has no other such part.

Whether a `get` accessor is a pure getter is decided by its root method (see the [Identifiers](#identifiers) section), so that all the accessors that override or implement one another have the same kind:
+ If the root method is abstract, or declared in an interface, the `get` accessor is a pure getter. Every accessor that overrides or implements it must then be pure-eligible.
+ Otherwise, the `get` accessor is a pure getter if its root method is pure-eligible. Every accessor that overrides it must then be pure-eligible too.

An accessor that must be pure-eligible and isn't is not supported. A `get` accessor that is not a pure getter is translated to a method, as specified in the [Accessor Methods](#accessor-methods) section.

A pure getter is translated to a function with no parameter, with the `reads *` clause, which allows it to read any object, as the frame clause of methods allows them to modify any object (see the [Frame](#frame) section):

```text
function <<#name>>(): <<type>>
    reads *
{
    <<guards>>
    <<expression>>
}
```

Here `<<#name>>` is the name the accessor method would have, *guards* are the assertions of the function guards, if any (see the [Function Guards](#function-guards) section), and *expression* is the expression of the accessor, or the backing field for an auto-property, translated as specified in the [Expressions](#expressions) section.

A pure getter is state-free if it is neither `virtual`, `override`, `sealed override` nor `abstract`, is not declared in an interface, is its own root method, which excludes a getter that implements an interface getter, and one of the following holds:
+ It belongs to an auto-property whose backing field is `readonly`, that is, a property with no `set` accessor.
+ Its expression, the expressions of its function guards, and the conditions of its preconditions and postconditions, satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), where `this`, the parameters of an extension block (see the [Extension Blocks](#extension-blocks) section) and the return value of a postcondition are allowed as parameters are, for the reason given in the [Pure Methods](#pure-methods) section. The reads of other state-free pure getters that this allows are not followed in a cycle: a getter whose expression reads itself, directly or indirectly, is not state-free.

A state-free pure getter reads only `const` fields, and is translated without the `reads *` clause, so that a lambda can read it (see the [Lambda Expression](#lambda-expression) section). The decision doesn't depend on the code that uses the getter, so that the translation of a class doesn't depend on other classes.

The following is informative. A getter that implements an interface getter is not state-free, because Dafny derives the default `decreases` clause of a function from its `reads` clause, and requires the function that implements another one to have a `decreases` clause below or equal to that of the function it implements. Without `reads *`, the implementing function is rejected with the error `function's (possibly automatically generated) decreases clause must be below or equal to that in the trait`, and an explicit `decreases` clause doesn't avoid it.

Dafny allows a trait to implement an inherited function that has no body, but not to redeclare a function that has one. Overriding is therefore translated differently than for methods:
+ A pure getter that is neither `virtual`, `override`, `sealed override` nor `abstract` is translated to the function above, in the trait of its class.
+ A pure getter that is abstract, or declared in an interface, is translated to the function above without its body, in the trait of its class or interface. An `abstract override` pure getter gets no function, since the function it overrides already has no body.
+ For a pure getter that is `virtual`, `override` or `sealed override`, the trait of its class gets an implementation function, whose name is the hash of the full documentation comment ID of the accessor with the `b_` prefix, and whose body is *expression*. If the getter is `virtual`, the trait also gets the function above without its body. Then, each class that is not abstract, and that has this property or inherits it, gets the function above in its Dafny class, with the body `<<#implementationName>>()`, where `<<#implementationName>>` is the name of the implementation function of the most derived override of the getter in that class.

Since the Dafny classes are never extended, giving them the body of the function is equivalent to overriding: a call through a trait reaches the most derived override, as in C#. A `base` access of a pure getter in a derived class is translated to a call of the implementation function of the overridden getter, as for methods (see the [Call](#call) section).

A pure getter has no frame clause. Its contracts give `requires` and `ensures` clauses, as specified in the [Contracts of Pure Getters](#contracts-of-pure-getters) section.

The following is informative. A pure getter that reads a field of an object that can be `null`, or performs an operation that can overflow, is checked by Dafny as any expression: such an error is reported in the getter.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the functions outside *type* and *expression*, including `reads *`, have the property name as their counterpart.

### Static Members

A class can have static methods, fields, properties and a static constructor. Dafny allows static methods and functions in a trait, but has no mutable static state: the static fields of a class are represented by the fields of a single object, its static state, as specified below.

A class with the `static` modifier is a static class. It is translated into the trait only, as an abstract class (see the [Class](#class) section), since C# doesn't allow instances of a static class.

#### Static Methods

A static method is translated as specified in the [Method](#method) section, in the trait of its class, with `static` written before `method`:

```text
static method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
```

A static method has no `this`, and is its own root method (see the [Identifiers](#identifiers) section). It is named, has a frame clause and contracts, and can throw, as any other method. A static method that is a pure method is translated to a static function (see the [Pure Methods](#pure-methods) section).

A call of a static method has one of the following patterns, the second one being used in the class that declares the method or in a class derived from it:

```text
<<type>>.<<name>><<typeArguments>>(<<arguments>>)
```

```text
<<name>><<typeArguments>>(<<arguments>>)
```

Translation result:

```text
<<#type>><<classTypeArguments>>.<<#name>><<typeArguments>>(<<arguments>>)
```

Here `<<#type>>` is the hash of the class that declares the called method, as given by the semantic model, with the `t_` prefix, or the hash of the structure with the `x_` prefix (see the [Readonly Structures](#readonly-structures) section), or the fixed name of the newtype of an integer type or of `char`, such as `char16` for `char.IsAsciiDigit` (see the [Types](#types) section). *classTypeArguments* contains the type arguments of that class, translated as specified in the [Types](#types) section, and is empty if the class is not generic. *name*, *typeArguments* and *arguments* are translated as in the [Call](#call) section, and the call is translated in place or hoisted with the same rules. `<<#type>>`, *classTypeArguments* and the following `.` have the C# *type* as their counterpart, or the method name in the second pattern.

The class or the structure that declares the called method can be declared in the [CAWD framework](#cawd-framework). A static method of a structure declared in the framework is called with these rules whether the .NET structure is readonly or not, such as `System.HashCode.Combine`: the framework declares the structure as a datatype, which holds its static members. Only the values of a structure that is not readonly are not supported (see the [Readonly Structures](#readonly-structures) section), and the framework declares no instance member for such a structure.

#### Extension Methods

An extension method is a static method of a static class, whose first parameter has the `this` modifier. The modifier is ignored, and the method is translated as any static method.

A call in the reduced form `<<receiver>>.<<name>><<typeArguments>>(<<arguments>>)` calls the static method with *receiver* as its first argument. It is translated as the call `<<type>>.<<name>><<typeArguments>>(<<receiver>>, <<arguments>>)`, where *type* is the static class, the static method is obtained with `IMethodSymbol.ReducedFrom`, and its type arguments are those of the call. As in C#, *receiver* is evaluated first. The rules on *receiver* in the [Call](#call) section don't apply: *receiver* is an argument, which can be `null` if the type of the parameter allows it. The added `,` has the `.` that follows *receiver* as its counterpart.

#### Extension Blocks

```text
extension<<typeParameters>>(<<receiverType>> <<receiver>>) <<constraints>> { <<members>> }
```

An extension block declares extension members in a static class. *typeParameters* and *constraints* can be empty, and so can *receiver*, for a block that declares only static members. *receiverType* must have no modifier: a `ref`, `in`, `ref readonly` or `scoped` receiver is not supported. Attributes follow the [Attributes](#attributes) section.

*members* can contain methods and properties, instance or static, with the forms of the [Method](#method) and [Properties](#properties) sections, except that they cannot be `virtual`, `abstract` or `override`. Extension operators and other members are not supported. A static method that is a guard polyfill is accepted and not translated, and its calls are translated as calls of the .NET method (see the [Argument Guards](#argument-guards) section).

C# implements each extension member, and each accessor of an extension property, with a static method of the static class, its implementation method, given by `IMethodSymbol.AssociatedExtensionImplementation`. The implementation method of an instance member has the receiver as an added first parameter, and the type parameters of the block before those of the member. The translation follows this implementation:
+ An extension method, or an accessor of an extension property, is translated as its implementation method, a static method of the static class (see the [Static Methods](#static-methods) section). Its name is the hash of the signature of the implementation method, such as `get_IsValid(My.Namespace.TypeContract)`, its parameters are those of the implementation method, and its body is the body of the member, where *receiver* is translated to the hash of the first parameter, with the `p_` prefix, based on the documentation comment ID of the implementation method.
+ A `get` accessor of an instance extension property that is pure-eligible (see the [Pure Getters](#pure-getters) section) is a pure getter: it is translated to a static function whose only parameter is the receiver, as for a static property (see the [Static Properties](#static-properties) section), without `reads *` if it is state-free.
+ A use of an extension member, such as `<<value>>.<<name>>(<<arguments>>)`, `<<value>>.<<name>>` or `<<type>>.<<name>>(<<arguments>>)`, is translated as a call of its implementation method, with *value* as its first argument for an instance member, as for the reduced form of an extension method (see the [Extension Methods](#extension-methods) section). A read of a pure getter is a function call, translated in place.
+ The contracts of an extension member are those of its documentation comment (see the [Contracts](#contracts) section), and *receiver* is translated in its conditions as in its body.

The following is informative. Since the names come from the implementation methods, which are static methods of the static class, two blocks of the same class that declare members with the same name for different receiver types give different Dafny names.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation of a member have the counterparts of a static method or property, and the added receiver parameter has *receiver* as its counterpart, or the `extension` keyword for a block without *receiver*.

#### Static State

A class that has static fields, other than `const` fields, or static auto-properties, has a static state, translated as follows and written after the class in its `DafnyFile`:

```text
trait <<#stateName>> extends object
{
    <<staticFields>>
}

function {:axiom} <<#stateFunction>>(): <<#stateName>>
```

Here `<<#stateName>>` is the hash of the class with the `z_` prefix, and `<<#stateFunction>>` is the same hash with the `s_` prefix. The function has a contract if the class has static fields that contain objects whose state is partly known (see the [Created Static Objects](#created-static-objects) section).

*staticFields*: each static field is translated as an instance field (see the [Fields](#fields) section): `var` for a field, and `const` for a `readonly` field, without the initializer unless the value of the field is known (see the [Known Static Values](#known-static-values) section). The backing field of a static auto-property is translated the same way (see the [Auto-Properties](#auto-properties) section). A static field whose type cannot be `null` must have an initializer.

A generic class must not have static fields, other than `const` fields, nor static auto-properties. In C#, each closed type, such as `Box<int>` or `Box<string>`, has its own static fields.

A `const` field doesn't give any declaration: its uses have a constant value, and are translated as specified in the [Constants](#constants) section. Its type must be supported.

The following is informative. A Dafny function always returns the same value for the same arguments, so `<<#stateFunction>>()` is the same object everywhere, as the static fields of a class are shared in C#. `{:axiom}` allows the function to have no body, and the trait has no class, since Dafny never needs to create the object. The static fields follow the rules of instance fields: a call can modify a `var` field, since the frame clause allows a call to modify any object (see the [Frame](#frame) section), while a `const` field keeps its value. A `static readonly` field that holds a single instance, as in the singleton pattern, is therefore known to be the same object across calls.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result outside *staticFields* have the class name as their counterpart.

#### Static Field Access

A static field is accessed as `<<type>>.<<name>>`, or as `<<name>>` in the class that declares it or in a class derived from it. The translation result is:

```text
<<#stateFunction>>().<<#name>>
```

Here `<<#stateFunction>>` is the function of the static state of the class that declares the field, and `<<#name>>` is the hash of the field, with the `f_` prefix. The access follows the rules of the [Field Access](#field-access) section, including its hoisting when the statement contains a hoisted call, and can be the target of an assignment (see the [Expression Statement](#expression-statement) section). A `readonly` static field can be assigned only in the static constructor (see the [Static Initialization](#static-initialization) section). A static field access can be used in a condition of a contract.

`<<#stateFunction>>()` and the following `.` have the C# *type* as their counterpart, or the field name in the second form.

#### Static Properties

The accessors of a static property are static methods, translated as specified in the [Accessor Methods](#accessor-methods) and [Static Methods](#static-methods) sections, or static functions for a pure getter (see the [Pure Getters](#pure-getters) section):

```text
static function <<#name>>(): <<type>>
    reads *
{
    <<expression>>
}
```

A static property cannot be `virtual`, `override` or `abstract`. The `get` accessor of a static auto-property is a pure getter, whose *expression* reads the backing field in the static state, as a static field access. The `set` accessor assigns it the same way. A static property access is a call of its accessors, translated as specified in the [Property Access](#property-access) section, with the call forms of the [Static Methods](#static-methods) section.

#### Static Initialization

C# runs the initializers of static fields and the static constructor of a class once, before the first use of the class, at a time that the code doesn't control. The translated code has no corresponding point. For this reason, Dafny knows nothing of the initial values of static fields, beyond their types: no code assumes that the static constructor has run, or has not run. The only exception is a `readonly` static field whose value is known (see the [Known Static Values](#known-static-values) section).

To verify the initialization code nonetheless, a class that has static fields or static auto-properties with an initializer, or a static constructor, gets a static initializer method, written after the class in its `DafnyFile`. This method is never called:

```text
method <<#initializerName>>()
    modifies (iset o: object {:nowarn} | true)
{
    <<initialization>>
    <<body>>
}
```

Here `<<#initializerName>>` is the hash of the class with the `a_` prefix.

*initialization*: for each static field and each backing field of a static auto-property, in the order of declaration, with the order of the parts for a partial class (see the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section):
+ For a field that is not `readonly`, with an initializer: `<<#stateFunction>>().<<#field>> := <<initializer>>;`. Without an initializer, if the field has a default value: `<<#stateFunction>>().<<#field>> := <<default>>;`.
+ For a `readonly` field with an initializer: `var _ := <<initializer>>;`. A `const` field cannot be assigned, so the initializer is only evaluated, and verified. If the type of the field is a nullable value type, or `mpq_t?` or `mpz_t?`, the variable is declared with this type, as in `var _: Nullable<int32> := NoValue;`: Dafny cannot infer it from a value that is `null`. The same applies in a constructor to an initializer that is only evaluated.

*body*: the body of the static constructor, translated as the body of a method, except that an assignment of a `readonly` static field, `<<target>> = <<value>>;`, is translated to `var _ := <<value>>;`. A static constructor has the pattern `static <<name>>() { <<body>> }` or `static <<name>>() => <<expressionBody>>;`, converted as for a constructor (see the [Constructors](#constructors) section). If the class has no static constructor, *body* is empty.

A static initializer method cannot throw: an exception that would leave it is translated to `assert false;` (see the [Exception Exits](#exception-exits) section). In C#, such an exception makes the class unusable.

The following is informative. The static constructor sees the values that *initialization* assigns to fields that are not `readonly`, as in C#, but not the values of `readonly` fields, which are unknown. This only makes the verification of the static constructor less precise.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the method outside *initialization* and *body* have the name of the static constructor as their counterpart, or the class name if there is none. Each statement of *initialization* has the initializer as its counterpart, or the field name for a default value, except for the translated initializer itself, which follows the usual rules.

#### Known Static Values

The value of a `readonly` static field, or of a static auto-property without a `set` accessor, is known if the field has an initializer that satisfies the three conditions below. The field is then translated to a `const` field of the static state with its value, whatever its type:

```text
const <<#name>>: <<type>> := <<initializer>>
```

so that the value is known wherever the field is read, including in a condition of a contract. For example, after `static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(1);`, Dafny knows that `PollInterval` is positive. A precondition of *initializer* that Dafny cannot prove is reported on the field, as well as in the static initializer method.

The conditions are:
+ The initializer is exact: it satisfies the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), it creates no delegate, and no part of it is hoisted. It can therefore call state-free pure methods and framework functions that read no mutable state, and read other `readonly` static fields. The creation of an object or of an array is not exact, except that of `mpq_t` and `mpz_t`, which are translated to numbers.
+ The field is safe: no code can read it before it is set. The other `readonly` static fields that the initializer reads, directly or in the methods that it calls, are safe too, whether or not their value is known.
+ The value doesn't depend on itself, including through the contracts of the methods that it calls, and through the initializers of the fields that these read: Dafny rejects such a constant.

A static field is safe if its type has no static constructor, and if none of the following initializers can lead to code that reads the field: its own initializer, those of the static members declared before it in the same part of the type, and all those of the other parts, since C# doesn't define the order of the parts. A field without an initializer is safe if its type has no static constructor. Any member can have such an initializer, including an event.

An initializer leads to the code of the methods, accessors, operators and constructors that it uses, with the initializers of the instance members and the constructors of the base classes, and to that of the members that these use, directly or indirectly. The use of another type leads to the initializers of all its static members and to its static constructor. An initializer that leads to code that is not known is treated as if it read the field. This is the case of:
+ A call that a derived class, or a type that implements an interface, can replace.
+ The invocation of a delegate. The creation of a delegate runs none of its code, and leads to nothing.
+ The use of a member without a source, if its receiver, an argument or a type argument is neither a constant nor a value of an inert type: `string`, `mpq_t`, `mpz_t`, an enum, a structure without a source whose type arguments are inert types, or an array of inert types. The elements added by the initializer of a new collection have the same condition. A concatenation or an interpolation of strings calls the `ToString` method of its operands, and has this condition too.
+ The creation of an instance of a class that derives from a class without a source, other than `object`.
+ Any statement or expression that this check doesn't list, such as `foreach`, `using`, `lock`, `await` or `with`. `InitializationPath` has the list of those that it follows.

The following is informative. In C#, code that runs during the initialization of a class can read a static field that is not set yet, and gets its default value:

```csharp
static readonly int Count = Compute();
static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(1);
static int Compute() => Interval > TimeSpan.Zero ? 1 : 0;
```

`Count` is 0, and Dafny would prove that it is 1 if the value of `Interval` was known. When a field is safe, any code that reads it runs after the initialization has set it, or in another thread that waits for it. An initializer that throws an exception makes the class unusable, so no code reads its fields. This is a trusted assumption: a member without a source, when it is given only values of inert types, doesn't call the code of the compilations, for example through a handler registered earlier, or by reflection.

#### Created Static Objects

A safe `readonly` static field whose initializer creates an object has no known value, but the postconditions of the constructor that remain true are known. The function of the static state then names its result, and has one `ensures` clause for each of these postconditions, in the order of the fields and of the tags:

```text
function {:axiom} <<#stateFunction>>(): (result: <<#stateName>>)
    ensures <<arguments>>(<<precondition>>) ==> (<<postcondition>>)
```

*arguments* is `var <<#parameter>>: <<type>> := <<argument>>; ` for each parameter of the constructor that the conditions use. There is one `(<<precondition>>) ==> ` for each precondition of the constructor. The conditions are translated as in the contract of the constructor, with `result.<<#name>>` instead of `this`. For example, after `static readonly Date MinValue = new(1, 1, 1);`, Dafny knows that `MinValue.Year` is 1 if a postcondition of the constructor is `Year == year`.

This applies if all the following is true:
+ The initializer is `new <<type>>(<<arguments>>)` or `new(<<arguments>>)`, without an object initializer, which could change what the constructor ensures. The created type is the type of the field, has a source and is not generic.
+ The field is safe, and so are the other `readonly` static fields that the initializer reads, directly or in the code that it leads to.
+ This code uses no static field of the type that declares the field. Otherwise, the proof of the constructor could rely on the clauses that it must establish.
+ All the preconditions of the constructor can be used. The clauses stop at the first postcondition that cannot be used, since the next ones can be well-formed only because of it.

A condition can be used if it reads no mutable state, if neither it nor the methods that it calls use a static field, in their bodies or in their contracts, and if the arguments of the parameters that it uses are exact (see the [Known Static Values](#known-static-values) section) and use no static field either.

The following is informative. The preconditions are proved by the static initializer method. They are repeated in each clause because a clause without them would be false for a creation that doesn't meet them: Dafny would then prove anything, including these preconditions.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of a clause outside *argument* have the `condition` attribute of a condition as their counterpart.

The other static fields have an unknown value: Dafny knows their type only.

### Contracts

The contracts of a method, an instance constructor or an accessor, its code member in the sense of the C#V Analyzer Specification, are the conditions of the `<precondition>` and `<postcondition>` tags that apply to it, as specified in that specification, in the sections on these tags, in the Contract Tags On Properties And Indexers section and in the Condition Validity section:
+ The tags of a method or of a constructor are in its documentation comment. The tags of a primary constructor are in the documentation comment of its type.
+ The tags of an accessor are in the documentation comment of its property. A tag without `accessor` attribute applies to every accessor of the property, a tag with `accessor="get"` to the `get` accessor, and a tag with `accessor="set"` to the `set` or `init` accessor. The `<nothrow>` tag applies to the accessors in the same way.

The translation reads the tags from the syntax of the documentation comment (`DocumentationCommentTriviaSyntax`), not from the XML returned by `ISymbol.GetDocumentationCommentXml()`, so that the positions of the conditions in the source are known (see the counterparts below).

A contract tag that the C#V Analyzer Specification reports as not supported on its member (CSV2000), as malformed, or with an `accessor` attribute that is not valid (CSV2011), or whose condition is not valid according to its Condition Validity section for one of the code members it applies to, is not supported. The condition is bound as specified in that section, including the `result` keyword and, with the C#V compiler, the `old` operator (see the [C#V Extensions](#cv-extensions) section), for each code member it applies to. A compiler warning on the condition doesn't make it invalid, even in a project that reports warnings as errors: for example, `items.Any()` after the precondition `items is not null` gives the warning CS8604. The `cref` attribute and the description are ignored. The `<nothrow>` tag is used to decide whether a method or an accessor can throw (see the [Throwing Methods](#throwing-methods) section).

The `<inheritdoc>` tag is not resolved: a method, a constructor or a property has only the contracts written in its own documentation comment. If an overriding method or accessor, or a method or accessor that implements an interface member, doesn't have contracts compatible with those of the member it overrides or implements, Dafny reports an error, mapped to the method or property name.

#### Contract Clauses

Each precondition gives a `requires` clause, and each postcondition an `ensures` clause, in the order of the tags. They are written after the signature of the method, with the `requires` clauses before the frame clause, and the `ensures` clauses after it:

```text
method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    requires <<precondition>>
    modifies (iset o: object {:nowarn} | true)
    ensures <<postcondition>>
{
    <<body>>
}
```

This applies to all the forms of the translation of a method: with or without a body, with or without a return value, including the methods of accessors (see the [Accessor Methods](#accessor-methods) section) and static methods. The clauses of constructors, of pure getters, and of the assignments that bypass an accessor are specified in the following sections. For a method translated into a dispatcher method and an implementation method (see the [Virtual and Overriding Methods](#virtual-and-overriding-methods) section), both methods get the same clauses: the body of the implementation method is verified against them, `base` calls rely on them, and the dispatcher method only calls the implementation method.

A postcondition describes a normal return. For a method that can throw (see the [Throwing Methods](#throwing-methods) section), each `ensures` clause is therefore written:

```text
    ensures result.Normal? ==> (<<postcondition>>)
```

The added tokens have the `condition` attribute of the tag as their counterpart.

#### Nullable Analysis Attributes

Some attributes of the `System.Diagnostics.CodeAnalysis` namespace state a condition on a normal return, or on the arguments of a call. On a method, a local function or an accessor of the compilation, or on one of their parameters or return values, each of them gives a clause to that member, added after the clauses of its contract tags, and written with the same rules: a `requires` clause before the frame clause, and an `ensures` clause after it, written `ensures result.Normal? ==> (<<condition>>)` for a method that can throw (see the [Contract Clauses](#contract-clauses) section). The clauses of a pure getter follow the [Contracts of Pure Getters](#contracts-of-pure-getters) section, and those of a virtual, overriding or abstract member are written in the same declarations as the clauses of its contract tags. Constructors get no clause from these attributes.

In the following table, *p* is the parameter that carries the attribute, or the parameter named by its argument, and *condition* is a C# condition, translated as specified in the [Conditions](#conditions) section, where `result` is the return value of the member:

| Attribute | Clause |
| --------- | ------ |
| `[NotNull]` on a parameter *p* | `ensures p != null` |
| `[return: NotNull]` | `ensures result != null` |
| `[NotNullWhen(b)]` on a parameter *p*, in a member that returns `bool` | `ensures result == b ==> p != null` |
| `[NotNullIfNotNull(nameof(q))]` on the return value | `ensures q != null ==> result != null` |
| `[NotNullIfNotNull(nameof(q))]` on a `ref` or `out` parameter *p* | `ensures q != null ==> p != null` |
| `[DisallowNull]` on a parameter *p* that is not `out` | `requires p != null` |
| `[MemberNotNull(m1, ..., mN)]` on a method or an accessor | `ensures m1 != null && ... && mN != null` |
| `[MemberNotNullWhen(b, m1, ..., mN)]` on a method or an accessor that returns `bool` | `ensures result == b ==> (m1 != null && ... && mN != null)` |
| `[DoesNotReturn]` on a method | `ensures false` |
| `[DoesNotReturnIf(true)]` on a `bool` parameter *p* | `ensures !p` |
| `[DoesNotReturnIf(false)]` on a `bool` parameter *p* | `ensures p` |

`==>` is translated as the `implies` operator of the [C#V Extensions](#cv-extensions) section, and `!= null` stands for `.HasValue` on a nullable value type. The following rules apply:
+ A clause is not added when its condition always holds, such as `[NotNull]` on a parameter whose type cannot be `null` (see the [Types](#types) section).
+ For a `ref` or `out` parameter, an `ensures` clause applies to its final value, as in a postcondition tag that names the parameter (see the [Reference Parameters](#reference-parameters) section). A `requires` clause of a `ref` parameter applies to its incoming value, and *q* in `NotNullIfNotNull` is the value of that parameter on entry.
+ The members *m1* to *mN* of `MemberNotNull` and `MemberNotNullWhen` are fields of the type, instance or static, or properties whose `get` accessor is a pure getter, as in a condition, where they are accessed through the implicit `this` or the type. Another member is not supported.
+ An attribute used where the table gives no clause, such as `NotNullWhen` in a member that doesn't return `bool`, is ignored, as C# ignores it.

The attributes stay ignored elsewhere, such as on fields and properties, which would need invariants, and so do `MaybeNull`, `MaybeNullWhen` and `AllowNull`: they allow `null` in a type that the translation declares as not `null`, which a clause can't express. The methods declared in the framework and those of external types get no clause from their attributes, only from their contracts in the catalog (see the [CAWD Framework](#cawd-framework) section).

A method of the compilation that overrides or implements a method, and whose C# return type is a reference type that cannot be `null`, while the return type of its translated declaration can, since it has that of the method it overrides or implements (see the [Methods With Different Nullable Annotations](#methods-with-different-nullable-annotations) section), gets the clause `ensures result != null`, written as the clause of an attribute, and with the method name as its counterpart. It is needed when the method overrides one of the framework or of an external type that has this clause, such as `Exception.ToString()`, and lets the callers use the result without a test.

The following is informative:
+ Dafny proves each `ensures` clause in the body, and each `requires` clause at each call, so the attributes are checked rather than trusted.
+ `[DoesNotReturn]` describes a method that always throws or never ends: `ensures false` makes Dafny prove that no normal return is reached, and lets the caller know that the code after the call is unreachable. For a method that cannot throw, the `throw` statements of the body are already `assert false;`, and the clause adds nothing to them.
+ An `ensures` clause describes a normal return only: a method with `[NotNull]` on a parameter can still throw when the argument is `null`. A call with a `null` argument is an error only if a precondition states it, such as `[DisallowNull]`, or the precondition needed by a `throw` of an `ArgumentNullException`, which is translated to `assert false;` (see the [Throw Statement](#throw-statement) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of a clause given by an attribute have the attribute as their counterpart, and so does the name of a member of `MemberNotNull` or `MemberNotNullWhen`, written as a string or with `nameof`.

#### Contracts of Constructors

The contracts of a constructor give clauses to the members of its translation (see the [Constructors](#constructors) section):
+ The Dafny constructor, and each initializer constructor of the C# constructor (see the [Object and Collection Initializers](#object-and-collection-initializers) section), get a `requires` clause for each precondition and an `ensures` clause for each postcondition.
+ The body method gets the same clauses, with the `requires` clauses of the phase one facts of the constructor, then those of its base facts, if any, then the invariant clause of its class, if it has invariants, after those of its preconditions (see the [Phase One Facts](#phase-one-facts), [Exception Classes](#exception-classes) and [Invariants](#invariants) sections).

```text
method <<#bodyName>>(<<parameters>>)
    requires <<precondition>>
    requires <<phaseOneFact>>
    modifies (iset o: object {:nowarn} | true)
    ensures <<postcondition>>
{
    <<remainingBody>>
}

constructor <<#constructorName>>(<<parameters>>)
    requires <<precondition>>
    modifies (iset o: object {:nowarn} | true)
    ensures <<postcondition>>
{
    <<defaults>>
    <<initialization>>
    new;
    <<bodyCalls>>
}
```

Constructors cannot throw, so an `ensures` clause is never written with `result.Normal? ==>`. The additional Dafny constructor of a record, used by `with` expressions, gets no clause, since C# doesn't call the constructors of the record in a `with` expression (see the [With Expression](#with-expression) section).

The constructor of a readonly structure is translated to a static method that returns the created value (see the [Structure Constructors](#structure-constructors) section). It gets the clauses of a method that returns a value, and in a postcondition, `this`, explicit or implicit, is translated to `result`.

An old value of the C#V compiler (see the [C#V Extensions](#cv-extensions) section) in a postcondition of a constructor is not supported (code 6009) if its operand reads mutable state, or uses `this`, explicitly or implicitly. This applies to all the constructors, including primary constructors and the constructors of readonly structures. An operand that satisfies this rule, such as a parameter or a constant, has the same value on entry and on exit, and is translated without `old`.

The following is informative. In C#, the state on entry of a constructor is the state after its `base(...)` or `this(...)` initializer, before the first statement of its body. The Dafny constructor and the initializer constructors have no such state: for them, `old` gives the state before the creation, where the new object is not allocated, and Dafny reports an error for `old(this.<<field>>)`. The body method starts in this state, but the phase one assignments of the constructor are moved out of it (see the [Phase One Assignments](#phase-one-assignments) section), so the values of the `readonly` fields on entry are not known there either.

The following is informative:
+ A precondition of a constructor doesn't use `this`, explicitly or implicitly, as the Condition Validity section of the C#V Analyzer Specification requires. Dafny doesn't allow it in a `requires` clause of a constructor either.
+ Dafny checks the preconditions of K0 at each creation, and the preconditions of K(i), for i from 1 to n, at its body call in *bodyCalls* (see the [Constructor Chain](#constructor-chain) section), where the arguments of the *initializer* of K(i-1) are the parameters of K(i). This is later than in C#, which checks them when K(i) is called, before the field initializers of C(i). The difference is visible only if a precondition depends on state that the first phase or the bodies of the constructors of base classes modify: Dafny may then report an error at the body call, mapped to the `base` or `this` keyword.
+ The postconditions of K(i) apply after its body call: the remaining body of a derived constructor can rely on the postconditions of the constructors of its base classes.
+ A guard clause such as `if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));` is translated to `assert false;` in the `if` block (see the [Throw Statement](#throw-statement) section). The precondition `count >= 0` makes this block unreachable, and Dafny can prove it.

#### Contracts of Pure Getters

A pure getter is translated to a function (see the [Pure Getters](#pure-getters) section). Each precondition gives a `requires` clause, written before `reads *`, and each postcondition an `ensures` clause, written after it. A state-free pure getter has no `reads *` clause (see the [Pure Getters](#pure-getters) section). If the getter has postconditions, the function names its result `result`:

```text
function <<#name>>(): (result: <<type>>)
    requires <<precondition>>
    reads *
    ensures <<postcondition>>
{
    <<expression>>
}
```

Each function declared for the getter has the clauses of the getter it is declared for: the function without body in a trait or an interface, the implementation function of a getter that is `virtual`, `override` or `sealed override`, and the function of a Dafny class, which has the clauses of the most derived override whose implementation function it calls. Dafny checks that the clauses of a function are compatible with those of the function it overrides, as for methods.

The following is informative. Dafny proves the postconditions of a function from its body alone. A postcondition of the `get` accessor of an auto-property, such as `result >= 0`, holds only if every assignment of the property keeps it, which Dafny can verify only with class invariants, which this version doesn't support. Such a postcondition can therefore be proven only if it follows from the type of the property.

#### Assignments That Bypass Accessors

Some assignments of an auto-property assign its backing field directly, instead of calling the method of its `set` accessor, and an `init` accessor has no method (see the [Auto-Properties](#auto-properties) section). These assignments bypass the accessor:
+ The phase one assignments of a constructor (see the [Phase One Assignments](#phase-one-assignments) section).
+ The assignments of an auto-property in the constructor of a readonly structure (see the [Structure Constructors](#structure-constructors) section).
+ The members of an object initializer whose values are given to an initializer constructor (see the [Object and Collection Initializers](#object-and-collection-initializers) section).
+ The members of a `with` expression (see the [With Expression](#with-expression) and [Structure With Expression](#structure-with-expression) sections).
+ All the assignments of an auto-property of the guarded state of a class with mutable invariants (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section), in a statement or in an object initializer. Its `set` accessor has no method.

At these assignments, the preconditions of the accessor are checked as follows:
+ For a member given to an initializer constructor, each precondition gives a `requires` clause of the initializer constructor, after the clauses of the preconditions of the C# constructor, where `value` is translated to the parameter of the member.
+ Otherwise, each precondition gives the statement `assert <<condition>>;`, written before the assignment, where `value` is translated to the translated value of the assignment. If that value is a call or a creation, it is first evaluated into a temporary variable (see the [Temporary Variables](#temporary-variables) section), which then replaces it in the assignment and in the conditions. For a `with` expression on a record, the statements are written before the creation, with the argument of the member in place of the value. A `with` expression on a structure whose members have accessors with preconditions is hoisted as a creation (see the [Call Hoisting](#call-hoisting) section), so that the statements can be written before it.

A precondition of an accessor that is bypassed in one of these assignments must not use `this`, explicitly or implicitly, as in a precondition of a constructor: Dafny doesn't allow it in a `requires` clause of a constructor nor in the first phase, and the object that C# would give to the accessor doesn't exist yet in the translation of a `with` expression. This applies to every precondition of an `init` accessor, and of a `set` accessor without method.

The postconditions of the accessor are not translated at these assignments: Dafny knows the value of the backing field after the assignment.

The following is informative. The postconditions of a `set` accessor of an auto-property are verified in its method. The postconditions of an `init` accessor, or of a `set` accessor without method, are not verified.

Counterparts (see the [Token Mapping](#token-mapping) section): `assert` and `;` have the `condition` attribute of the tag as their counterpart, as `requires` has. The tokens of the condition follow the rules of the [C#V Extensions](#cv-extensions) section, except for `value`, whose translation keeps the counterparts of the translated value, or has the member as its counterpart for the parameter of an initializer constructor.

#### Invariants

The invariants of a class or a structure are the conditions of the `<invariant>` tags of its documentation comment, in all its parts (see the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section), as specified in the C#V Analyzer Specification, and, for a class, the invariants of its base classes. A class or a structure has invariants if this list is not empty. A tag that the C#V Analyzer Specification reports, with CSV2012 to CSV2015, is not supported.

Each condition is one of the following:
+ An immutable invariant, if it reads no mutable state: it satisfies the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), where `this` is allowed as a parameter is.
+ A mutable invariant, if the only mutable state it reads is state of `this` that only the code of its assembly can write, as specified in the [Invariants Over Mutable State](#invariants-over-mutable-state) section. Only a class has mutable invariants, since the structures of the translation are readonly.

Any other condition is not supported: with code 6001 if the state it reads is that of `this` or static, which the analyzer reports, and with code 6006 if it is the state of another value, such as `Count` in `Items.Count`.

In the rest of this section, and in the other sections that refer to it, the invariants of a type are its immutable invariants. A class whose invariants are all mutable is translated as a class without invariants, with the additions of the [Invariants Over Mutable State](#invariants-over-mutable-state) section.

The invariant of the type is the conjunction of its invariants, separated by ` && `, in this order: the invariants of the base classes, from the most distant one, then the invariants of the type, in the order of the source, with the order of the parts for a partial type. Each condition is translated as specified in the [Conditions](#conditions) section, with `this`, explicit or implicit, translated to `x`.

A class with invariants gets the following declarations, written after the class in its `DafnyFile`:

```text
type e_<<#name>><<typeParameters>> = x: <<#trait>><<typeArguments>> | <<invariant>> witness *
type d_<<#name>><<typeParameters>> = x: <<#trait>>?<<typeArguments>> | x != null ==> <<invariant>> witness *
function {:axiom} l_<<#name>><<typeParameters>>(x: <<#trait>><<typeArguments>>): e_<<#name>><<typeArguments>>
    ensures l_<<#name>><<typeArguments>>(x) == x
```

Here `<<#name>>` is the hash of the class, `<<#trait>>` its trait, *typeParameters* the type parameters of the class, and *typeArguments* the same type parameters, used as type arguments. A structure with invariants gets the first and the third declarations, with the datatype of the structure in place of `<<#trait>>`, and no `d_` declaration, since a structure cannot be `null`: a nullable structure type is `Nullable<e_<<#name>>>`.

Wherever the C# type appears, in the type of a field, a parameter, a return value, a local variable, an element of an array or a tuple, or a type argument, it is translated to `e_<<#name>>`, or to `d_<<#name>>` if it can be `null`, as specified in the [Types](#types) section. The trait, the Dafny class and the datatype keep their names in the declaration of the type, in the `extends` clauses of derived types, and in the translation of `this`. Every value of the type is therefore known to satisfy the invariant, including a parameter, the receiver of a call, and the elements of a collection, and Dafny proves the invariant wherever a value is converted to the type:
+ Each Dafny constructor and each initializer constructor of a class with invariants gets the clause `ensures <<invariant>>`, with `x` translated to `this`, before its other `ensures` clauses (see the [Contracts of Constructors](#contracts-of-constructors) section), so that a postcondition can use the members that require the invariant of `this`. Dafny proves it in the constructor, and the value of a creation then satisfies it.
+ The additional Dafny constructor of a record, used by `with` expressions, gets no invariant clause, since it cannot prove it from arbitrary parameters. It gets instead, for each field, the clause `ensures this.<<#field>> == <<#parameter>>`, and Dafny proves the invariant where the result of the `with` expression is converted to the record type, from the invariant of the receiver and from the values given, normalized as specified in the [Auto-Properties](#auto-properties) section.
+ The static method of a constructor of a structure with invariants returns `e_<<#name>>`, and Dafny proves the invariant at its return. The default value of such a structure, and the value of a `with` expression on it, are converted to the type where they are used, and Dafny proves the invariant there.

`this`, in a member of a class or a structure with invariants, has the type of the trait or the datatype, which is not known to satisfy the invariant by its type. For this reason, the following members get the clause `requires <<invariant>>`, with `x` translated to `this`, before their other `requires` clauses (see the [Contract Clauses](#contract-clauses) section), even if they have no contract:
+ An instance method, the method of an accessor, a pure getter and a pure method, translated as a function, whose root method (see the [Identifiers](#identifiers) section) is declared in a class or a structure with invariants: the invariant is that of the type that declares the root method, so that an override has the clause of the member it overrides, as Dafny requires. Both the dispatcher method and the implementation method get it. A member whose root method is declared in an interface or in the framework, such as an implementation of an interface method or an override of `ToString`, gets no clause.
+ The body method of a constructor of a class with invariants, with the invariant of the class, after the clauses of its facts (see the [Contracts of Constructors](#contracts-of-constructors) section).
+ A local function that uses `this` (see the [Local Function Statement](#local-function-statement) section), with the invariant of the member that contains it, if that member gets one, or of the class, if that member is a constructor.

A getter or a pure method that the invariant of the type calls, such as the getter of `Count` in the invariant `Count >= 0`, gets no clause: the subset type of the invariant would depend on itself.

Every value of the type satisfies the invariant, so the clause holds at no cost at a call through a value of the type. A call on `this` must prove it: in a member that gets the clause, it is known, and in the body method of a constructor, too. A Dafny constructor proves the invariant of each class of its chain at the body call of each body method, from the first phase, before running any code that uses `this`, and a structure constructor proves it where it uses `this` as a value, such as in `this.Validate()`. A use of `this` as a value, other than as the receiver of a member access, is therefore translated to `l_<<#name>><<typeArguments>>(this)`. A conversion to a class with invariants from one of its bases, in a type pattern, an `as` operator or a `catch` clause (see the [Patterns](#patterns), [As Operator](#as-operator) and [Try Statement](#try-statement) sections), converts the value to the trait first, then applies `l_<<#name>><<typeArguments>>` to the result.

A class with invariants used as a bound of a type parameter (see the [Type Parameters](#type-parameters) section) is not supported, since a Dafny bound is a trait and cannot be a subset type.

The following is informative:
+ The function `l_<<#name>>` has no body: it is an axiom, which states that every instance of the type satisfies the invariant. This is true of every instance created by the translated code: the invariant reads only `const` fields, which are assigned in the first phase of a Dafny constructor and never change, and every Dafny constructor ensures the invariant, so it holds from the end of the first phase. The creations of a `with` expression and of the static methods of a structure are converted to the type, and checked, where they are used. Dafny reports an error for a constructor that doesn't establish the invariant, so the axiom holds in a program that Dafny verifies.
+ The prototype that validated this translation, with Dafny 4.11, is described in C-Sharp-V/Analyzer#12.
+ The default value of a structure with invariants, and the elements of an array of such a structure or of a class with invariants created with `new <<type>>[<<size>>]`, may not satisfy the invariant: Dafny reports an error where it cannot prove that they do, as for the elements of an array of a type that cannot be `null` (see the [Array Creation](#array-creation) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the declarations of the subset types and of the conversion function, outside the translated conditions, have the name of the type as their counterpart, and the tokens of a translated condition have their counterparts in the `condition` attribute of its tag. The tokens added around a converted value, `l_<<#name>>` and its parentheses, have that value, `this` or the pattern, as their counterpart.

#### Invariants Over Mutable State

A mutable invariant (see the [Invariants](#invariants) section) holds for every instance, except while a member modifies the instance. Each member that modifies an instance proves it, before other code can run, and the rest of the program assumes it. A mutable invariant doesn't change the types of the translation: only the immutable invariants of a class give it subset types.

The guarded state of a class is made of its instance fields that are not `readonly`, and of its instance auto-properties that have a `set` accessor and are neither `virtual`, `abstract` nor `override`, if no other assembly can write them. The captured parameters of a primary constructor are not part of it. No other assembly can write a field, or a property, if one of the following holds for the field, or for the `set` accessor:
+ It is `private`, `private protected` or `internal`, or the class, or a type that contains it, is.
+ It is `protected` or `protected internal`, and other assemblies can derive neither from the class nor from a class of the assembly derived from it: each of these classes is `sealed`, is not accessible from other assemblies, or has only `private`, `private protected` and `internal` constructors.

If the assembly has an `InternalsVisibleTo` attribute that names an assembly that is not a test assembly, what is `internal` or `private protected` is accessible from another assembly, and these rules only accept what is `private`, or contained in a `private` type. A test assembly is an assembly whose name, without the public key that can follow it in the attribute, ends with `.Test`, `.Tests`, `.UnitTests` or `.IntegrationTests`, ignoring case. The code of a test assembly is not checked, and is trusted to keep the invariant: it is not part of the product, so a test that breaks an invariant doesn't change what is proved of the product. The name is used because the attribute gives nothing else: the properties of the other project, such as `IsTestProject`, are not known when the assembly is compiled.

A `set` accessor that implements an accessor of an interface, in the class or in a derived class, can always be written from other assemblies, since it can be called through the interface.

All the code that can write the guarded state is therefore in the compilation of the class, and is translated with the checks specified below. Another assembly could not be trusted to keep the invariant: the contract catalog doesn't represent invariants, so its verification would not report anything.

A condition is a mutable invariant of a class if it satisfies the rules of an immutable invariant, except that it also reads, through `this`, explicitly or implicitly, at least one of the following:
+ A member of the guarded state of the class that declares the tag. The guarded state of a base class is not allowed: the members that change it prove the invariants of the base class, and not that of the derived class.
+ A pure getter or a pure method of the class that declares the tag, which is neither `virtual`, `override` nor `abstract`, doesn't implement a member of an interface, and whose expression, and the conditions of whose contracts, satisfy the same rules.

As for an immutable invariant, a value read from the guarded state can be used only in a way that reads no mutable state: `Name.Length > 0` is a mutable invariant if `Name` is a `string` property of the guarded state, and `Items.Count > 0` is not supported if `Items` is a `List<int>`.

The mutable invariant of a class is the conjunction of the mutable invariants that the class itself declares, in the order of the source, separated by ` && `. The mutable invariants of a base class belong to that class only. A class with mutable invariants gets the following declaration, written after the class in its `DafnyFile`:

```text
lemma {:axiom} j_<<#name>><<typeParameters>>(x: <<#trait>><<typeArguments>>, unchecked: set<object>)
    ensures x !in unchecked ==> (<<mutableInvariant>>)
```

Here `<<#name>>`, `<<#trait>>`, *typeParameters* and *typeArguments* are those of the [Invariants](#invariants) section, and *mutableInvariant* is the mutable invariant of the class, with `this`, explicit or implicit, translated to `x`.

##### Checks

A writer of a class C is a method, an accessor, the body method of a constructor, a static initializer method, a local function or a lambda translated to a closure (see the [Closures](#closures) section), of C or of any other type of the compilation, that assigns the guarded state of C, for `this` or for another instance, including in an object initializer, or that is the body method of a constructor of C. A lambda or a local function is a writer on its own account: its assignments don't make its containing member a writer. A Dafny constructor and an initializer constructor are also writers if their first phase contains such an object initializer, for example in the initializer of a field: they get the same statements, where the end of the first phase is an exit. For each class C with mutable invariants of which it is a writer, a member gets the following statements:
+ At the beginning of its body, `ghost var q_<<#name>>: set<<<#trait>><<typeArguments>>> := {};`, which holds the instances that the member has modified and not yet checked. In the body method of a constructor of C that is called first in its constructor chain, the initial value is `{this}`: the fields can still have their default values, which may not satisfy the invariant. In the body method of another constructor, it is `{}`, since the invariant has been proved before.
+ After each assignment of the guarded state of C, `q_<<#name>> := q_<<#name>> + {<<receiver>>};`, where *receiver* is the instance assigned. The assignment of an auto-property assigns its backing field, as specified in the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section: a call of the accessor would be a writer that must keep the invariant on its own, and two properties could not be changed together. A call in the assigned value is hoisted, so that the assignment is not the statement of a call. If the receiver is not `this`, a parameter or a local variable that the assignment doesn't change, it is first stored in a temporary variable.
+ Before each call, `assert forall x <- q_<<#name>> :: <<mutableInvariant>>;` followed by `q_<<#name>> := {};`. A call is any statement that calls a Dafny method or constructor: a call of a method, an accessor, a local function or a closure, a creation, an `await`, and the calls that enter and exit a `lock` statement. A Dafny function, such as a pure getter, modifies nothing and runs no other code, and its call is not preceded by a check.
+ Before each exit, normal or exceptional, the same `assert` statement. When a `return` or `throw` statement is in a `try` statement, the exit is where the translated member returns, after the `catch` and `finally` blocks.
+ For each loop, the same `assert` statement followed by `q_<<#name>> := {};`, before the loop, at the end of its body, and before each `continue` statement that applies to it. The translated `while` statement gets the clause `invariant q_<<#name>> == {}`, before its other clauses.

The body method of a constructor is called first if its *initializer* is not `this(<<arguments>>)`, and if no base constructor of its constructor chain has a body method, nor is a framework constructor with clauses (see the [Constructor Chain](#constructor-chain) section). It then gets, after its phase one facts (see the [Phase One Facts](#phase-one-facts) section), the clause `requires this.<<#field>> == <<value>>` for each field of the guarded state of C, where *value* is the last value that the field gets in the first phase: its default value, the value of its initializer, or that of a phase one assignment. As for phase one facts, there is a clause only if *value* is a constant or a parameter of the constructor, if Dafny can compare the values of the type with `==`, and if no object initializer of the compilation gives the field to an initializer constructor, as it does for a `required` member, since the value is then another one. There is no clause either for a field that another constructor of the chain assigns in the first phase, after this one. A constructor whose invariant depends on another value, such as the result of a call, must assign it in its body.

A Dafny constructor and an initializer constructor of a class don't assign the guarded state of `this` after their first phase, but the instance they create has the mutable invariants of its class and of its base classes. After `new;`, and before the first body call, they get `assert <<mutableInvariant>>;`, with `x` translated to `this`, for each class of the constructor chain with mutable invariants, except the class whose body method is called first. The body method of a base constructor can call a member overridden in a derived class, which assumes the invariant of the derived class.

The additional Dafny constructor of a record with mutable invariants, used by `with` expressions, gets the clause `ensures this.<<#field>> == <<#parameter>>` for each field, as for immutable invariants. The invariant of the result of the `with` expression is proved with an `assert` statement immediately after its creation, whether the member that contains the expression is a writer or not, after applying the axiom to the receiver.

An assignment of the guarded state of a class with mutable invariants in code that is not translated, such as a part of the class that is generated or a nested type that is unverified (see the [Generated Code](#generated-code) and [Unverified Code](#unverified-code) sections), is not supported (`UncheckedInvariantWrite`), and is reported on the assignment.

##### Assumptions

In the following, *unchecked* is `q_<<#name>>` in a writer of the class, and `{}` elsewhere. The axiom is applied, for each class with mutable invariants:
+ To `this`, with the statement `j_<<#name>>(this, <<unchecked>>);`, in each instance member of the class and of the classes derived from it that is translated to a Dafny method, and in the closures and local functions that use `this`: at the beginning of the body, after each call, at the beginning of the body of each loop, and after each loop. In the body method of a constructor, this also applies, and gives nothing for the class of the constructor until its invariant has been checked.
+ To another receiver, where an expression in a statement reads the guarded state, or calls a pure getter or a pure method that has a clause for the invariant (see below): the read `<<receiver>>.<<member>>` is translated to `(j_<<#name>>(<<receiver>>, <<unchecked>>); <<receiver>>.<<member>>)`.
+ To the receiver of an assignment of the guarded state, if it is not `this`, with the statement `j_<<#name>>(<<receiver>>, <<unchecked>>);` before the assignment, so that the members that are not assigned are known to be consistent.
+ In the conditions of the contracts of a Dafny method or constructor, in the second form, including for `this`, always with `{}` as *unchecked*: these conditions are evaluated on entry and at exit, where no instance is unchecked. This includes the operands of old values, where the form is inside `old(...)`. In a loop invariant and in an assertion, *unchecked* is that of the member.
+ In the condition of a loop and in a loop invariant, in the second form, including for `this`, since they are evaluated where no statement can be written.

The axiom is not applied in a Dafny lambda, which can be evaluated later, while an instance is unchecked.

A pure getter or a pure method that is not state-free, and whose root method is declared in a class with mutable invariants, gets the clause `requires <<mutableInvariant>>`, with `x` translated to `this`, before its other `requires` clauses. A getter or a pure method that the invariant calls, directly or indirectly, gets no clause, nor does the getter of an auto-property without contracts, which only reads its backing field. The axiom is applied neither in the expression of a function nor in the conditions of its contracts, since a writer can call the function while an instance is unchecked.

The following is informative:
+ `j_<<#name>>` is an axiom, as `l_<<#name>>` is. It is true in a program that Dafny verifies, because only the writers of the class, which are all in its compilation, change the guarded state, and each of them proves the invariant of the instances it changed before any other code runs. Unlike for immutable invariants, Dafny doesn't report a check that the translation forgets: an assignment that is not recorded in `q_<<#name>>`, or a missing check at an exit, makes the axiom false, and anything can then be proved.
+ Since a pure getter or a pure method doesn't assume the invariant of an instance other than `this`, a static pure method such as `static int GetLength(Range r) => r.High - r.Low;` is reported if it needs the invariant of `r`. It can be an instance method, or get a precondition.
+ A loop that ends because a mutable property decreases, and that contains a call, needs another condition, such as a counter: the call can change the property.
+ The axiom says nothing of the instances of `q_<<#name>>`. A statement such as `High = High + n;`, after `Low = Low + n;`, reads the state of an unchecked instance, and is not an error.
+ A class meant to be derived from in other assemblies can have a `private` `set` accessor, and a `protected` method that checks the value and assigns it: the check is then in the class.
+ A writer can break the invariant between two assignments, but not during a call: a private method that expects or leaves a broken invariant is reported by Dafny, at the check before the call or at its exit. The assignments can be grouped in one method, or the call moved after them.
+ An `await` is a call, during which other code can run. After it, a condition tested before, such as `amount <= Balance`, must be tested again before `Balance` is reduced.
+ As for the other properties of the state, the verification assumes that the instances shared between threads are accessed only under the same lock (see the [Lock Statement](#lock-statement) section).
+ The ghost set makes the verification of a long writer slower. In a prototype, a method with 80 assignments and 40 calls timed out after 25 seconds, and one with 40 assignments and 20 calls took 4 seconds.
+ The prototypes that validated this translation, with Dafny 4.11, are described in C-Sharp-V/CawdTranslation#87.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the `assert` statements have the name of the member as their counterpart, or the name of the constructor in a Dafny constructor, or `with` for a `with` expression, so that an invariant that is not kept is reported on the member that breaks it. The tokens of the declaration of the axiom, outside the translated condition, have the name of the type as their counterpart, and those of the condition have their counterparts in the `condition` attributes of the tags. The other tokens added to a statement or an expression have the first token of that statement or expression as their counterpart.

#### Conditions

A condition is translated as specified in the [Expressions](#expressions) section, with the following differences:
+ A condition is not in a statement, so nothing can be hoisted from it: a condition must contain no call and no creation, except calls of framework functions (see the [Framework Function Call](#framework-function-call) section), calls of pure methods (see the [Pure Methods](#pure-methods) section), and LINQ sources, chains and queries (see the [LINQ](#linq) section), which are expressions. Lambdas and invocations of `Func` values are expressions, and can be used (see the [Lambda Expression](#lambda-expression) and [Invocation](#invocation) sections). A property read is supported only if its `get` accessor is a pure getter or a framework function, since it is then a function call (see the [Pure Getters](#pure-getters) and [Property Access](#property-access) sections).
+ In a postcondition, the `result` keyword is translated to `result`, the name of the return value in the translation of the method, including the method of a `get` accessor, or of the result of a pure getter (see the [Contracts of Pure Getters](#contracts-of-pure-getters) section), or to `result.value` if the method can throw (see the [Outcome Type](#outcome-type) section), or to `result.value.0` if it can throw and has `out` or `ref` parameters (see the [Out and Ref Parameters](#out-and-ref-parameters) section). It cannot clash with a translated C# name, since all of them are hashed. `@result` is an identifier, translated as any other name.
+ Parameters are translated to their hashes, which are the same in the dispatcher method and the implementation method, and in the body method and the Dafny constructors of a constructor. The implicit `value` parameter of a `set` accessor is translated to the hash of the parameter of its method (see the [Accessor Methods](#accessor-methods) section), except at an assignment that bypasses the accessor (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section).
+ `this` is translated as in the members of the type, except in a postcondition of the constructor of a readonly structure (see the [Contracts of Constructors](#contracts-of-constructors) section).

The following is informative. A condition is an expression of the method, the constructor or the accessor, evaluated before the call for a precondition and after the call for a postcondition. Dafny checks that a precondition is met at each call, and that a postcondition holds when the method returns. Since the frame clause allows a call to modify any object (see the [Frame](#frame) section), postconditions are what Dafny knows of the state after a call.

#### C#V Extensions

When the translation library runs in the context of the C#V compiler, conditions can use the extensions of C#V:
+ The `implies` operator is translated to `(<<left>> ==> <<right>>)`. It is also supported in code, as specified in the [Binary Operators](#binary-operators) section.
+ In a postcondition, the `old` operator, written `old <<operand>>`, gives the value of *operand* on entry to the member, as specified in the `old` operator specification of the C#V compiler. It is translated to `old(<<operand>>)` if *operand* reads mutable state, and to `<<operand>>` otherwise, as specified below.

The translation library references the Roslyn assemblies of the stock compiler, and is not built against those of the C#V compiler. The C#V compiler declares its own Roslyn assemblies, with the same names and public key and a higher version, and a caller that creates its compilations with them loads them in place of the stock ones: the library then receives the syntax nodes and the operations of the C#V compiler. The library recognizes the extensions by names that only the C#V assemblies declare:
+ The C#V compiler gives the `implies` operator a binary operation whose operator kind is a value that the stock `BinaryOperatorKind` enum doesn't declare, and that the C#V enum names `Implies`: the library recognizes the operator by that name. Its operands have the type `bool`, since C#V defines it on `bool` only.
+ The C#V compiler gives the `old` operator a unary operation whose operator kind is a value that the stock `UnaryOperatorKind` enum doesn't declare, and that the C#V enum names `Old`: the library recognizes the operator by that name. The type of the operation is the type of its operand.

With the stock compiler, no source gives these operations: `implies` is not an operator, and `old` is an identifier, so that a postcondition such as `Count == old Count + 1` has a syntax error and is not valid.

Old values are bound as specified in the Condition Validity section of the C#V Analyzer Specification. A postcondition is parsed with `SyntaxFactory.ParseExpression` and parse options that have the feature `csharpv-postcondition`, where `old` and `result` are keywords, and a precondition without it. The C#V compiler then gives `old <<operand>>` as a `PrefixUnaryExpressionSyntax` of kind `OldExpression`, and `result` as a `ResultExpressionSyntax` node, and the stock compiler ignores the feature. The parsed condition is inserted as a syntax node in the copy of the syntax tree where conditions are bound, since that copy is parsed as regular code, where `old <<operand>>` doesn't parse, and each `ResultExpressionSyntax` node is replaced by the return value variable. A condition that uses `old` in a way that the Condition Validity section reports as invalid, such as `old result`, `old (old x)`, an `out` parameter or a variable declared in the condition outside the operand, or an operand without a natural type, is not supported (code 6001).

*operand* reads mutable state if it doesn't satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), where `this` and the parameters of the member are allowed as parameters are. Dafny warns about `old` applied to an expression that reads no mutable state, since `old` then has no effect, and the warning fails the verification. The rules of lambdas are stricter than those of Dafny: an operand that reads no mutable state in Dafny but doesn't satisfy them, which the C#V Analyzer usually reports with CSV2016, is translated with `old`, and Dafny reports the warning. In *operand*:
+ A `ref` parameter is translated to `<<#incoming>>`, its value on entry (see the [Out and Ref Parameters](#out-and-ref-parameters) section).
+ A parameter passed by value, `in` or `ref readonly` is translated as elsewhere in the postcondition. A parameter passed by value cannot be assigned (see the [Parameters](#parameters) section), and the argument of an `in` or `ref readonly` parameter doesn't change during the call (see the [In Parameters](#in-parameters) section): its value on entry is its value on exit.

In a postcondition of a pure getter, which is translated to a function (see the [Contracts of Pure Getters](#contracts-of-pure-getters) section), `old <<operand>>` is always translated to `<<operand>>`: Dafny doesn't allow `old` in a function, and a pure getter doesn't modify the state, so the value of *operand* on entry is its value on exit.

In a postcondition of a constructor, an old value is supported only if its operand reads no mutable state and doesn't use `this`, explicitly or implicitly (see the [Contracts of Constructors](#contracts-of-constructors) section).

Counterparts (see the [Token Mapping](#token-mapping) section):
+ `requires` and `ensures` have the `condition` attribute of their tag as their counterpart.
+ The tokens of a condition have their counterparts in the value of the `condition` attribute, as for any expression. That value is XML text: characters can be escaped, such as `&lt;` for `<` and `&amp;` for `&`, and the value can span several lines of the comment. The condition is parsed from the unescaped text, so the translation keeps, for each character of that text, its position in the source, and converts the spans of the parsed condition to spans of the source with these positions.

#### Contract Helpers

The contract helpers are the members of the class `CSharpV.Contracts.Proof`, whose source is in the package C-Sharp-V.ContractHelpers. They state in a condition what plain C# cannot express, and never run. They exist only in the conditions of the `<precondition>`, `<postcondition>` and `<invariant>` tags, and in those of the contract catalog: in code, including the condition of `Loop.Invariant`, C# reports that `Proof` doesn't exist.

If the text of a condition contains `Proof` or `Content`, the condition is bound with the class:
+ The source of the class is parsed with C# 14, whatever the version of the project, in a compilation of its own, named `CSharpV.Contracts.Proof`, with the references of the project. The copy of the compilation where the condition is bound references that compilation directly, without emitting it: it has errors if the target framework has no spans, or doesn't support them as type arguments.
+ The directive `global using global::CSharpV.Contracts;` is added to the copy, in a tree of its own. It applies whatever the version of C#. A type `Proof` of the code, or a member `Content` of the type of the value, is used in place of the helper, as C# specifies.
+ The version of the project applies to the rest of the condition. An error that a feature needs a newer version of C# (CS8370, CS8400, CS8773, CS8936, CS9058, CS9202, CS9260, and those of older versions), or that the target framework doesn't support a span as a type argument (CS9240), is ignored if it is reported on the name of a helper. Any other error makes the condition invalid (code 6001).
+ An `out` argument is not valid in a condition, except a discard, `out _`, in the call that is the argument of `Succeeds`.

A helper is translated as follows, where a *sequence* is translated as the source of a LINQ call (see the [LINQ](#linq) section):

| Helper | Translation |
|---|---|
| `<<value>>.Content` | The sequence of the elements of *value*, a span, an array, a collection of the framework, a string or a LINQ chain |
| `Proof.Split(<<text>>, <<separator>>)` | The sequence `SplitText(<<text>>, <<separator>>)` |
| `Proof.ForAll(<<start>>, <<end>>, i => <<condition>>)` | `(forall <<i>>: int32 {:nowarn} \| <<start>> <= <<i>> < <<end>> :: <<condition>>)` |
| `Proof.Exists(<<start>>, <<end>>, i => <<condition>>)` | `(exists <<i>>: int32 {:nowarn} \| <<start>> <= <<i>> < <<end>> :: <<condition>>)` |
| `Proof.ForAllPairs(<<items>>, (x, y) => <<condition>>)` | `(forall <<i>>: int, <<j>>: int {:nowarn} \| 0 <= <<i>> < <<j>> < <<length>> :: <<condition>>)`, where *x* and *y* are replaced with the elements at the positions *i* and *j*, in the indexed form of the sequence (see the [LINQ](#linq) section) |
| `Proof.HasSameElements(<<items>>, <<other>>)` | `HasSameElements(<<sequence of items>>, <<sequence of other>>)` |
| `Proof.Fits(<<calculation>>)` | `(<<lower>> <= <<exact calculation>> < <<upper>>)`, as specified below |
| `Proof.IsUnmodified(<<value>>)` | `(<<value>> == old(<<value>>) && <<value>>[..] == old(<<value>>[..]) && (forall <<o>>: <<type>> {:nowarn} \| old(allocated(<<o>>)) :: unchanged(<<o>>)) && ...)`, for each type that *value* can lead to, as specified below. The second operand is only for an array that is not nullable: Dafny doesn't deduce it from the fact that each element is unchanged |
| `Proof.ModifiesOnly(<<objects>>)` | `((forall <<o>>: object {:nowarn} \| old(allocated(<<o>>)) && <<o>> != old(<<object>>) && ... :: unchanged(<<o>>)))`, as specified below |
| `Proof.IsNew(<<value>>)` | `fresh(<<value>>)`, preceded by `<<value>> != null &&` if *value* can be `null` |
| `Proof.Succeeds(<<call>>)` | `CallResult<(<<types>>)>(<<number>>, (<<arguments>>))`, or *call* itself if it is translated to an expression |
| `Proof.IsSafeCall(<<call>>)` | `IsSafeCall<(<<types>>)>(<<number>>, (<<arguments>>))`, or `true` or `false` if the call is run by the translator |

Any other helper is not supported (code 6017).

A sequence given by `Content` or `Split`, or its value on entry, as in `old items.Content`, is not an object. It can be the source of a LINQ call, the argument of a helper or of a sequence parameter, or the value of a pattern `is var <<name>>`. Its property `Count` is translated to `(|<<sequence>>| as int32)`, and its element `<<sequence>>[<<index>>]` to the element of the sequence. Any other use is not supported (code 6017). A pattern `<<sequence>> is var <<name>>` is translated to `true`, and each use of *name* to the sequence itself: a lambda cannot capture a span, but it can capture this variable. A variable declared in the operand of `old` cannot be used outside of it (code 6017).

The parameters of a lambda that is an argument of `ForAll`, `Exists` or `ForAllPairs` are the variables of the quantifier, and its body is a part of the condition, not of a Dafny function. It can therefore read mutable state, such as an element of an array, which the lambda of a LINQ call cannot (see the [Lambda Expression](#lambda-expression) section). Whether the helper itself reads mutable state depends on its arguments and on that body. An argument that is not a lambda is translated as elsewhere, and applied to the variables.

The *exact calculation* of `Fits` has the Dafny type `int`, or `real` for `decimal`, so it cannot overflow:
+ The operators `+`, `-` and `*`, and the unary operators `+` and `-`, are translated to those of Dafny, `/` and `%` on integers to `CsDiv` and `CsMod`, and `*` and `/` on `decimal` to `RealProduct` and `RealQuotient`, the functions of the preconditions of these operators, since Dafny doesn't recognize a product of variables from one expression to another. Their operands are calculations, or values. The sum of a `DateTime` and a `TimeSpan`, and the other sums and differences of these types, are those of their ticks.
+ `Sum` is translated to `LinqTotalInt32` or `LinqTotalInt64`, the exact sum of the sequence.
+ A conversion between integer types, or from an integer type to `decimal`, doesn't change the number, even if its destination is smaller, since only the final result is compared.
+ Any other expression is a value, translated as elsewhere and converted to `int` or `real`, or to its ticks. Its own preconditions must be proved. This includes an `unchecked` expression.

The result is compared with the limits of the type of the argument: an integer type, `char`, `decimal`, `TimeSpan` or `DateTime`. Another type, such as `double`, and an argument that is not one of the calculations above, are not supported (code 6017).

The framework declares the following functions, whose names are fixed and not hashed:
+ `SplitText(text, separator)`, the parts of a string. `String.Split`, called with one character and no option, returns an array whose elements are those of this sequence, so that what a method finds about the parts is what the condition states.
+ `HasSameElements(items, other)`, which compares the multisets of the two sequences. Its postconditions state that the sequences have the same length, and that each element of one is in the other, which Dafny doesn't deduce from the multisets: without them, a caller doesn't know that a condition true for all the elements is still true. The elements must have the same type (code 6017). They are compared by reference if they are objects, including strings: two different strings with the same characters are not the same element, which can make a proof fail, but never makes a wrong one succeed.

##### Helpers on Objects

`IsUnmodified`, `ModifiesOnly` and `IsNew` compare the objects with those that existed on entry. They are supported only in the postconditions of a method, a local function or an accessor that is not asynchronous (code 6017). In the contract of a pure function, which changes and creates nothing, `IsUnmodified` and `ModifiesOnly` are translated to `true`, and `IsNew` to `false`.

The types that the value of `IsUnmodified` *can lead to* are its type, the element type of an array, the type arguments of a generic type, and the types of the instance fields, including private and inherited fields, of a type declared in the compilation, and so on. A class also leads to the fields of its derived classes, and an interface to the fields of the classes that implement it, for the non-generic types of the same assembly. The types of the condition are the arrays, classes and interfaces among them, except `object`, `string`, `IEnumerable<T>`, delegates and the types of MpfrDotNet. The comparison of the value itself is omitted if it reads no mutable state.

The objects of `ModifiesOnly` are its arguments, and the elements of an argument that is a tuple, evaluated on entry:
+ An object `<<object>>` adds `<<o>> != old(<<object>>)`.
+ A sequence given by `Content` adds `!(<<o>> is <<type>> && (<<o>> as <<type>>) in old(<<sequence>>))`, where *type* is that of the elements, which must be objects.
+ A span that can be written adds that *o* is not the array of the span, and, after the condition on objects, that the elements of that array outside of the span have not changed. A `ReadOnlySpan<T>` adds nothing.
+ Any other value is not supported (code 6017).

A loop hides what was not modified before it. If `IsUnmodified` or `ModifiesOnly` is a postcondition, or an operand of the `&&` operators of a postcondition, and doesn't use the return value or an `out` or `ref` parameter, it is also an `invariant` clause of every loop of the method.

Methods are declared with a frame that allows them to modify any object, and classes are translated to traits, so Dafny lacks facts that C# guarantees. If the method, or a method that it calls, has a postcondition with one of these two helpers, the following axioms are added to its body:
+ On entry, for the types of the values in the method, in its contract and in these postconditions, other than exceptions, `assume {:axiom} forall o: <<type>> {:nowarn} :: !((o as object) is <<other>>);`, for each other type that no object can have at the same time: two classes, neither of which derives from the other, a class and an array, a sealed class and an interface that it doesn't implement, two arrays or two constructed forms of a generic class with different types. Types with type parameters are not compared with those of the same definition.
+ On entry, for each type of collection of the framework, `assume {:axiom} forall o: <<type>> {:nowarn} | allocated(o) :: allocated(o.Elements());`, since the elements of a collection that exists are objects that exist.
+ After a call that changes only its receiver, `assume {:axiom} forall o: object {:nowarn} | old@<<label>>(allocated(o)) && o != <<receiver>> :: unchanged@<<label>>(o);`, where *label* and *receiver* are declared before the call. These calls are those of a method of a class of the `System.Collections.Generic`, `System.Collections.Concurrent` and `System.Collections.Immutable` namespaces that cannot be overridden and has no delegate parameter, and those of a set accessor of an auto-property that cannot be overridden.
+ After the creation of an object whose constructor, field initializers and base constructors only assign local variables and the fields and auto-properties of this object, and call only functions and constructors that do the same, the same without *receiver*.

A method that calls another one without such a postcondition usually cannot prove its own.

##### Helpers on Calls

`CallResult` and `IsSafeCall` are predicates without a body, declared by the framework. All that Dafny knows is that they have the same value for the same method, given by the *number* `0x<<hash>>`, the first 16 hexadecimal digits of the SHA256 hash of its documentation comment ID, and for the same arguments, a tuple with the types of the parameters other than `out` parameters. An argument that is `CultureInfo.InvariantCulture` is left out: no other object can be given to its parameter.

The method of the call must be static, or a constructor for `IsSafeCall`. Neither the method nor its type is generic. The arguments are values that cannot change: numbers, `bool`, `char`, `string`, enums, dates and durations, `Guid`, the types of MpfrDotNet, the nullable forms of these types, and `CultureInfo.InvariantCulture`. Otherwise the helper is not supported (code 6017).

If the argument of `Succeeds` is a call that is not translated to an expression, its result must depend only on its arguments (code 6017). This is the case if every method, constructor, accessor and operator that the method calls, directly or not, satisfies the following rules:
+ It is declared in the compilation, cannot be overridden and is not asynchronous. It reads no static field or auto-property, except constants and those with a type listed above that are read-only or never assigned, as specified below. It has no `lock`, no `using`, no event assignment, and no `foreach` on a type of the compilation. The comparison methods of the objects that it creates satisfy the same rules.
+ Or it is a framework function that reads no mutable state, a member, other than `GetHashCode`, of a type listed above, of an array or of the `System.Collections.Generic`, `System.Collections.Immutable`, `System.Linq` and `System.Text` namespaces, the constructor of `object`, `CultureInfo.InvariantCulture`, or a static method of .NET named `TryParse`, `TryParseExact` or `TryCreate`. As for integers in interpolated strings, the current culture is assumed not to change.
+ Or it is a member of `System.Index` or `System.Range`, the types of positions such as `[^1]` and `[..^1]`. The rule also applies if the compilation declares these types, as a polyfill package does for a framework that doesn't have them.
+ Or it is declared in another package, and a contract of its type in the catalog names it with `Succeeds`: it was checked with that contract.
+ Or it is a throw helper of an argument exception, such as `ArgumentNullException.ThrowIfNull`, or a guard polyfill (see the [Argument Guards](#argument-guards) section): it gives no result, and its condition is an assertion, which Dafny must prove.

A static field or auto-property with the attribute `[ThreadStatic]` is not accepted, even if it is read-only: its initializer runs for one thread only, and it has another value in the others. Otherwise, a static field that is not `readonly`, or a static auto-property that has a `set` accessor, is *never assigned* if all of the following hold:
+ No other assembly can write it, according to the rules of the [Invariants Over Mutable State](#invariants-over-mutable-state) section, applied to the static field or to the `set` accessor. A test assembly is trusted there in the same way: a test can change the value, and what is proved applies to the product, where no code changes it.
+ No code of the compilation that declares it can write it, including the code that is not translated, such as generated code. A write is an assignment of any form, including a compound assignment, `++`, `--` and a deconstruction, and any use of the field that gives a reference to it: a `ref` or `out` argument, a `ref` local variable or return value, the receiver of an extension member that takes it by `ref`, or the operator `&`. Its initializer is not a write. As for a `readonly` field, neither is an assignment in the static constructor of its type, outside of a lambda or a local function.

This rule only decides whether `Succeeds` and `IsSafeCall` accept the method. The field or the property is translated as any other one that can change: Dafny knows nothing of its value, and a condition that reads it still reads mutable state. For example, a library can limit the depth of its recursive methods with the property `public static int MaxDepth { get; internal set; } = 64;`, which its tests set to a lower value. If nothing else sets it, a condition can use `Succeeds` on a method that reads `MaxDepth`.

If the value can change, the message of code 6017 names the field or the property, and what prevents the rule from applying: the attribute, another assembly that can write it, or the place of the first write in the compilation.

Since the method can be called only with values and can reach no other object, it changes no object that existed on entry.

After a call of a method that satisfies these rules, if a condition of the program or of the catalog contains `Succeeds(` followed by its name, `assume {:axiom} <<result>> == CallResult<...>(...);` is added, before the assignment of the `out` arguments. The result of the call is then stored in a temporary variable.

`IsSafeCall` can be proved from the same precondition of the caller, or for constant arguments. If a precondition of a called method names a call whose arguments are constants, or parameters whose arguments are constants, the translator runs this call, and adds `assume {:axiom} IsSafeCall<...>(...);`, or its negation, on entry of the body of the method or of the function that contains the call. Only the following are run, since the result doesn't depend on the culture, the computer or, in practice, the version of .NET: the constructors of `Regex` with a pattern and with a pattern and options, `CompositeFormat.Parse(string)`, and the constructors and the `Parse` methods of `Guid` and `Version` with a string.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added by a helper have its name as their counterpart, and those added by an operator of an exact calculation have the operator.

### Exceptions

Dafny has no exceptions. A method that can throw returns an `Outcome` value, which is either a normal result or a thrown exception. After each call of such a method, the caller tests the outcome, and either continues or handles the exception: it propagates it to its own caller, or gives it to a `catch` clause (see the [Try Statement](#try-statement) section).

Only exceptions thrown by `throw` statements are represented, in the code of the compilation or in the framework. The following are not exceptions in the translation:
+ An exception of type `System.ArgumentException`, or of a type that derives from it, reports that a precondition is not met. Throwing it is translated to `assert false;`, which requires Dafny to prove that the `throw` statement cannot be reached (see the [Throw Statement](#throw-statement) section).
+ The exceptions that the runtime throws, such as when accessing a field through `null`, on an overflow in a checked context, or on a division by zero, are verification errors: Dafny reports an error if it cannot prove that they do not happen (see the [Types](#types) and [Expressions](#expressions) sections).

#### Throwing Methods

Whether a method can throw is decided as follows:
+ A method declared in the [CAWD framework](#cawd-framework) can throw if its contract in the contract catalog, resolved as specified below, documents an exception that is neither `System.ArgumentException` nor a type that derives from it, unless the contract states that the method doesn't throw, with the `<nothrow>` tag (its `ThrowBehavior` member is `ThrowBehavior.NoThrow`). A contract whose `ThrowBehavior` member is `ThrowBehavior.MayThrow`, but that documents no such exception, doesn't make the method throw: the exception to throw would not be known. The contract of a method is the `Contract` member of its entry, obtained with `TryGetMethodContract`. The contract of an accessor is a member of the entry of its property, obtained with `TryGetPropertyContract` and the documentation comment ID of the property without its `P:` prefix: `GetterContract` for a `get` accessor, and `SetterContract` for a `set` or `init` accessor. An accessor whose property has no entry in the catalog, or whose member is `null`, cannot throw, and neither can a method that has no entry in the catalog, such as `List<T>.Add`, whose documentation states no exception. The same rules apply to a method of an external type, with the contract version of its assembly (see the [External Assemblies](#external-assemblies) section). The framework applies the same rules when it declares the method, so that both agree on its Dafny signature.

  The contract of a framework method or accessor is resolved as follows. The entry of the method or of the property in the catalog can refer to the documentation of another member of the same kind, with its `InheritDoc` member:
  * `null`: the contract is given by the entry itself.
  * A `FullMemberName`: the catalog is queried again for that member, with `TryGetMethodContract` for a method and `TryGetPropertyContract` for a property, with the name of the assembly of its type, the assembly in the manifest if the framework declares the type, and the assembly that contains the type otherwise, and the contract version of that assembly in the framework description (see the [CAWD Framework](#cawd-framework) section).
  * `FullMemberName.Empty`: the inherited member is the method or the property that the member overrides, if any, and otherwise the first interface method or property that it implements, in the order given by Roslyn, that has an entry in the catalog. The catalog is queried again for it.

  The chain is followed until an entry whose `InheritDoc` member is `null`. Each entry of the chain can also have a contract of its own, which completes the contract it inherits, as specified in the *Inherited Contracts* section of the data model specification. The contract of the member is its effective contract, obtained by combining the contracts of the chain, starting from the entry whose `InheritDoc` member is `null` and ending with the entry of the member itself: the exceptions of each contract are added to those of the contracts it inherits, unless its `ThrowBehavior` member is `ThrowBehavior.NoThrow`, in which case the inherited exceptions are removed, and its `ThrowBehavior` member replaces theirs unless it is `ThrowBehavior.Unspecified`. For an accessor, the contracts combined are those of the same accessor, and a `null` accessor contract in an entry that has an `InheritDoc` member adds nothing. The preconditions and postconditions are not used by this rule, but give the clauses of the declaration (see the Contract Clauses section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). If the chain comes back to a member already queried, or if an inherited member has no entry in the catalog, the chain is abandoned, and the contract is given by the entry of the member itself, without the inherited documentation. In both cases the method remains declared, since it has an entry in the catalog or is an accessor.
+ Pure getters (see the [Pure Getters](#pure-getters) section), pure methods (see the [Pure Methods](#pure-methods) section) and framework functions (see the [Framework Function Call](#framework-function-call) section) cannot throw. They are Dafny functions, and the exceptions of a framework function are preconditions.
+ The body methods of constructors and the static initializer methods cannot throw (see the [Constructors](#constructors) and [Static Initialization](#static-initialization) sections).
+ Otherwise, the decision is made by the root method (see the [Identifiers](#identifiers) section), so that a method and the methods that override or implement it, which have the same Dafny name, also have the same Dafny signature:
  * If the root method has no source, and is declared in the framework, in an external type or in a compilation of the list, the method can throw if the root method can throw, according to the rules of this section, so that both have the same Dafny signature. A root method that the framework excludes doesn't decide, and the following rules apply.
  * If the root method has a `<nothrow>` tag (see the [Contracts](#contracts) section), the method cannot throw. The `<nothrow>` tag of an accessor is a tag of its property that applies to it.
  * Otherwise, if the root method is abstract, declared in an interface, or `virtual`, the method can throw, since an override can throw.
  * Otherwise, the method is its own root method, and it can throw if its body contains a `throw` statement that is not translated to `assert false;` (see the [Throw Statement](#throw-statement) section), or a call of a method that can throw, including a property access or assignment that calls an accessor method that can throw. A call inside a `try` statement counts, even if a `catch` clause handles all exceptions.

The last rule is applied to all methods together: a set of methods that call each other, and that have no other reason to throw, cannot throw.

This applies to accessor methods as to any method. The dispatcher method and the implementation method of a virtual or overriding method (see the [Virtual and Overriding Methods](#virtual-and-overriding-methods) section) have the same Dafny signature, so they both can throw or both cannot.

#### Outcome Type

The framework declares the following datatype, whose names are fixed and not hashed (see the [Types](#types) section):

```text
datatype Outcome<T> = Normal(value: T) | Thrown(exception: <<#exception>>)
```

Here `<<#exception>>` is the trait of `System.Exception`: the hash of `T:System.Exception` with the `t_` prefix.

The translation of a method that can throw differs from the translation specified in the [Method](#method) section as follows:
+ If the method returns a value, its return type is `Outcome<<<returnType>>>`, where *returnType* is the translated return type: `returns (result: Outcome<<<returnType>>>)`.
+ If the method doesn't return a value, it gets the return value `returns (result: Outcome<()>)`, where `()` is the Dafny type with a single value, also written `()`. If the method has a body, its translated body begins with the statement `result := Normal(());`.
+ The `return` statement assigns `Normal(<<value>>)` to `result` (see the [Return Statement](#return-statement) section).
+ The dispatcher method of a virtual or overriding method that doesn't return a value assigns the result of the call of the implementation method, as for a method that returns a value: `result := <<#implementationName>><<typeArguments>>(<<arguments>>);`.

Counterparts (see the [Token Mapping](#token-mapping) section): `Outcome<`, `()` and `>` in the return type have the C# return type as their counterpart. `result := Normal(());` at the beginning of the body has the method name as its counterpart.

#### Exception Exits

An exception exit is the translation of a point where an exception leaves the code being executed: a `throw` statement, or a call that returned a thrown exception. Given *exception*, the translated expression of the exception, the translation result of an exception exit is:
+ If the point is in the `try` block or in a `catch` block of a `try` statement, the translation result specified in the [Try Statement](#try-statement) section, for the innermost such `try` statement.
+ Otherwise, in a method that can throw and that has no `<nothrow>` tag: `return Thrown(<<exception>>);`.
+ Otherwise, `assert false;`. This applies to a method that cannot throw, to a method with a `<nothrow>` tag, to the body method of a constructor, and to a static initializer method. Dafny must prove that the point cannot be reached.

`return Thrown(<<exception>>);` leaves the method with an exception. Dafny doesn't require the postconditions of the method to hold, since they apply only to a normal return (see the [Contract Clauses](#contract-clauses) section).

#### Calls of Throwing Methods

A call of a method that can throw is always hoisted into a temporary variable, even in a direct position (see the [Calls and Creations](#calls-and-creations) section). Instead of the statement specified in the [Temporary Variables](#temporary-variables) section, it gives the statements:

```text
var <<temporary>>: Outcome<<<type>>> := <<call>>;
if <<temporary>>.Thrown?
{
    <<exit>>
}
```

Here *type* is the translated return type of the method, or `()` if it doesn't return a value, and *exit* is the exception exit, with `<<temporary>>.exception` as *exception*. The call is then replaced by `<<temporary>>.value`. A call statement of a method that doesn't return a value gives only these statements.

Creations are not affected, since constructors cannot throw.

The following is informative. After the test, Dafny knows that the call returned normally, and the postconditions of the called method apply. In the `if` block, it knows nothing about the exception beyond its type, `System.Exception`, nor about the state of objects, since the call can modify any object (see the [Frame](#frame) section). As a consequence, Dafny cannot prove properties that depend on which exception a call throws, or on the state after it throws.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of these statements outside *call* and *exit*, and the tokens of *exit*, have the C# call as their counterpart.

#### Exception Classes

`System.Exception` and all the public classes that derive from it in the reference assemblies of .NET, such as `System.InvalidOperationException` or `System.IO.IOException`, are declared in the framework (see the Exception Classes section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). The framework declares them without fields, so that they need no initialization in the first phase of a Dafny constructor (see the [Constructors](#constructors) section).

A class of the compilation can derive from a class declared in the framework only if the framework manifest marks it as derivable, and cannot derive from an external type (see the [External Types](#external-types) section). Every exception class is derivable, and so are other classes that the framework declares without fields, such as `List<T>`, `Dictionary<TKey, TValue>`, `HashSet<T>` and `Collection<T>` (see the Type Declarations section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). The rules of this section apply to all derivable classes. In the constructor chain of a class that derives from a derivable class, the *initializer* of the constructor whose class derives from the framework class, Kn (see the [Constructor Chain](#constructor-chain) section), calls no constructor with source: the framework constructor that it calls, the base constructor of the chain, is represented by its clauses, as specified below, and its arguments are ignored, except those that these clauses use.

The Dafny class of such a class must implement every method and function without body that its trait inherits from the traits of the framework: Dafny rejects a class that doesn't, with an error such as `class 'c_MyException' does not implement trait method 't_Exception.m_get_Message'`. The methods of the framework have no body, and a class of the compilation overrides few of them, such as the `get` accessor of `Message`. For this reason, the Dafny class of a class that is not abstract, and that derives from a class declared in the framework, directly or indirectly, redeclares each instance method and function of the framework that its trait inherits without body, and that no class of the compilation in its chain of base classes overrides, as the framework does for its own classes (see the Type Declarations section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)):

```text
method {:axiom} <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    modifies (iset o: object {:nowarn} | true)
    <<clauses>>
```

The redeclaration has the name, the type parameters, the parameters and the return type of the method of the framework, after substitution of the type arguments of the trait, including an `Outcome` return type if the method can throw (see the [Throwing Methods](#throwing-methods) section), the frame clause of all methods, the *clauses* that the framework manifest lists for the method in `MemberClauses`, if any, and no body. A function is redeclared in the same way, as `function {:axiom}`, if the framework manifest tells that it has no body, followed by `reads this` unless it reads no mutable state and by its *clauses*, and the `Elements` function of a collection as `function {:axiom} Elements(): BoundedSeq<<<elementType>>>`, followed by `reads this` unless `ElementsReadsNoState` is set, where *elementType* is the type argument of the `IEnumerable<T>` interface of the class. The framework declares the functions of its derivable classes in this form (see the Derivable Classes section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). A method or function inherited by several paths is redeclared once.

The *clauses* are the `requires` and `ensures` clauses of the declaration of the member in the Dafny model of its class, which the framework builder copies to the manifest, one per line, in the order of the model. Each name of a type parameter of the class declared in the framework, as the translation library names it in a generated declaration, is replaced in them with the type argument of the base class, translated as a type (see the [Types](#types) section). A name is an identifier that is not preceded by a letter, a digit, `_`, `'`, `?`, or a `.` that is not part of the `..` operator of a slice, and not followed by a letter, a digit, `_` or `'`. Dafny rejects a redeclaration whose postconditions don't imply those of the declaration it implements, and accepts one with the same clauses. Generated declarations have no contract, so a member of a generated class is redeclared without clauses.

A constructor of a derivable class can have clauses too: the `requires` and `ensures` clauses of its declaration in the class of the Dafny model, which the framework manifest lists in `MemberClauses` under the documentation comment ID of the constructor, with the same substitution of the type parameters. A framework constructor with clauses is a constructor that has an entry in `MemberClauses`. A parameter of a framework constructor is used by its clauses if its name appears in one of them, recognized as the names of type parameters above.

The Dafny class of a class of the compilation that is not abstract, and that derives from a derivable class, redeclares as a method each framework constructor with clauses that is the base constructor of one of its constructor chains:

```text
method {:axiom} <<#name>>(<<parameters>>)
    modifies (iset o: object {:nowarn} | true)
    <<clauses>>
```

*name* is the hash of the framework constructor with the `k_` prefix, the prefix of body methods (see the [Constructors](#constructors) section), *parameters* are the parameters of the framework constructor that its clauses use, in their order, translated as for a generated declaration, and *clauses* are its clauses. A framework constructor that is the base constructor of several chains is redeclared once.

In the Dafny constructor of the class, for each chain whose base constructor has clauses:
+ In *initialization*, the arguments of the parameters that the clauses use are assigned as those of the parameters of a constructor of the chain: for each such parameter, the statement `var <<#parameter>>: <<type>> := <<argument>>;`, where *argument* is the corresponding argument of the *initializer* of Kn, and the hash of the parameter is that of the framework constructor. The other arguments are ignored, and so are all the arguments of a framework constructor without clauses.
+ *bodyCalls* begins with the statement `this.<<#name>>(<<arguments>>);`, before the body call of Kn, where *arguments* contains the hashes of the parameters that the clauses use, separated by `, `. Dafny checks the preconditions of the framework constructor at this call.

The base facts of Kn are the postconditions of its base constructor that use none of its parameters. The body method of Kn gets a `requires` clause for each of them, `requires <<condition>>`, where *condition* is the clause without its `ensures` keyword, after the clauses of its phase one facts (see the [Phase One Facts](#phase-one-facts) section). Kn always has the same base constructor, whose call immediately precedes its body call in every chain that contains Kn, so the base facts hold at that body call.

The following is informative:
+ With the base facts, the remaining body of Kn, the bodies of the constructors of the derived classes, which follow, and their postconditions can rely on what the framework constructor guarantees, for example that a new `NameList : List<string>` is empty. A creation of the class gives its caller the postconditions of the constructor of the class, not the base facts, which the bodies of the constructors can invalidate: a constructor states what the caller can rely on, such as `Count == 0`, which the base facts let Dafny prove. The postconditions of a primary constructor are in the documentation comment of its class (see the [Contracts](#contracts) section).
+ A postcondition of the base constructor that uses one of its parameters is not a base fact, since that parameter is not a parameter of Kn. It still holds after the call of the redeclaration, in the Dafny constructor.
+ The arguments that are ignored are not evaluated, so their calls and the exceptions they could throw are not represented. Dafny doesn't know them either: in `sealed class MemberDictionary() : Dictionary<string, List<FullMemberName>>(StringComparer.Ordinal);`, the comparer of the dictionary is unknown, since no clause of the constructor uses it, but the dictionary is known to be empty after its creation.
+ The redeclaration is not a constructor, since a Dafny constructor creates an object, and is called only by the Dafny constructors of the class. Since it has no body, its postconditions are trusted, as those of the framework constructor are.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ The tokens of a redeclaration, of a method or of a framework constructor, have the name of the class of the compilation as their counterpart.
+ Each statement for an argument of a framework constructor has the argument as its counterpart, as in the [Constructor Chain](#constructor-chain) section.
+ The call of the redeclaration of a framework constructor in *bodyCalls*, and the base facts in the body method of Kn, have the `base` keyword of the *initializer* of Kn as their counterpart, or the base class in the base list for a primary constructor, or, if Kn has no *initializer*, the name of Kn, or the name of the class for an implicit constructor.

### Types

A type is translated as follows. Other types are not supported.

| C# type | Dafny type |
| ------- | ---------- |
| `bool` | `bool` |
| `sbyte` | `int8` |
| `byte` | `uint8` |
| `short` | `int16` |
| `ushort` | `uint16` |
| `int` | `int32` |
| `uint` | `uint32` |
| `long` | `int64` |
| `ulong` | `uint64` |
| `nint` | `int32` or `int64`, according to the `NativeIntegerSize` option (see the [TranslatorOptions Class](#translatoroptions-class)) |
| `nuint` | `uint32` or `uint64`, according to the `NativeIntegerSize` option |
| `char` | `char16` |
| `float` | `float32` (see the [Floating Point](#floating-point) section) |
| `double` | `float64` (see the [Floating Point](#floating-point) section) |
| `decimal` | `decimal128` (see the [Decimal](#decimal) section) |
| `MpirDotNet.mpq_t` and `MpirDotNet.mpz_t` of MpfrDotNet | `rational` and `integer`, or `Nullable<rational>` and `Nullable<integer>` if the type can be `null` (see the [Exact Rationals](#exact-rationals) section) |
| `string` | As a class (see the [Strings](#strings) section) |
| A single-dimensional array, `<<elementType>>[]` | `array<<<elementType>>>`, or `array?<<<elementType>>>` if the type can be `null` (see the [Arrays](#arrays) section) |
| `System.ReadOnlySpan<<<elementType>>>` or `System.Span<<<elementType>>>` | The subset type of the span datatype, with the `e_` prefix, followed by `<<<elementType>>>` (see the [Spans](#spans) section) |
| `System.Collections.Generic.IEnumerable<<<elementType>>>`, as the type of a sequence parameter | `BoundedSeq<<<elementType>>>` (see the [Sequence Parameters](#sequence-parameters) section) |
| `System.Func<<<parameterTypes>>, <<resultType>>>` | A total arrow type (see the [Lambda Expression](#lambda-expression) section) |
| A closure type, a delegate type other than a `Func` type, such as `System.Action<<<typeArguments>>>` | The trait of the delegate type, as a class (see the [Delegate Types](#delegate-types) section) |
| A task type, `Task`, `Task<<<resultType>>>`, `ValueTask` or `ValueTask<<<resultType>>>`, as the return type of a method | The result type of the method, *resultType* or none (see the [Asynchronous Code](#asynchronous-code) section) |
| An enum | The hash of the enum with the `u_` prefix (see the [Enums](#enums) section) |
| A readonly structure | The hash of the structure with the `x_` prefix, followed by *typeArguments* (see the [Readonly Structures](#readonly-structures) section), or with the `e_` prefix if it has invariants (see the [Invariants](#invariants) section) |
| A tuple type, `(<<type1>>, ..., <<typeN>>)` | `(<<type1>>, ..., <<typeN>>)` (see the [Tuples](#tuples) section) |
| A nullable value type, `<<type>>?` | `Nullable<<<type>>>` (see the [Nullable Value Types](#nullable-value-types) section) |
| A class | The hash of the class with the `t_` prefix, followed by `?` if the type can be `null`, then by *typeArguments*. For a class with invariants, the hash of the class with the `e_` prefix, or the `d_` prefix if the type can be `null`, followed by *typeArguments*, without `?` (see the [Invariants](#invariants) section) |
| An interface | The hash of the interface with the `i_` prefix, followed by `?` if the type can be `null`, then by *typeArguments* |
| A type parameter | The hash of the type parameter with the `g_` prefix |

*typeArguments* is empty for a type that is not generic. Otherwise, it is `<`, followed by the type arguments, each translated as specified in this section, separated by `, `, and by `>`. For example, `List<Foo?>?` is translated to `t_xxx?<t_yyy?>`, where `xxx` and `yyy` stand for hashes: Dafny writes the `?` of a generic type before its type arguments.

A type parameter type cannot be `null`, and a type parameter with the `?` annotation, such as `T?`, is not supported, except in the declarations of methods that have no source (see the [Nullable Type Parameters](#nullable-type-parameters) section).

In this specification, the integer types are `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `nint` and `nuint`, and the unsigned integer types are `byte`, `ushort`, `uint`, `ulong` and `nuint`. `char` is not an integer type, although C# converts it implicitly to some of them (see the [Expressions](#expressions) section).

The Dafny types of the integer types are declared in the [CAWD framework](#cawd-framework) as integers with the range of the C# type: for example, `int8` from -128 to 127, `uint32` from 0 to 4294967295, and `int64` from -2<sup>63</sup> to 2<sup>63</sup>-1. `char16` is declared as a UTF-16 code unit, an integer from 0 to 65535. C# `char` is a UTF-16 code unit, while Dafny `char` is a Unicode scalar value, which excludes the surrogates that C# strings can contain. `uint16` and `char16` have the same range but are distinct types, as `ushort` and `char` are in C#.

`nint` and `nuint` are translated to the Dafny types of `int` and `uint`, or of `long` and `ulong`, so a conversion between `nint` and the type of the same size is an identity conversion in Dafny (see the [Expressions](#expressions) section). Pointers are not supported.

Names of types and functions that have a fixed Dafny name, such as `int32`, `char16`, `StringLiteral`, `ArrayLength`, `TypeOf`, `Outcome`, `Elements` and `Nullable`, are not hashed and are not stored in `IdentifiersHashTable`. They cannot clash with hashed identifiers, which all begin with a one-letter prefix followed by `_`.

A class or an interface can be declared in the framework, rather than translated (see the [Translate](#translate-method) method). Its Dafny names follow the same rules in both cases.

A class is translated to its trait rather than to its Dafny class, so that a variable of that type can refer to an instance of a derived class.

A class or interface type can be `null` unless its `NullableAnnotation` is `NotAnnotated`. For example, in a nullable-enabled context, `Foo` is translated to the trait name and `Foo?` to the trait name followed by `?`. In a nullable-disabled context, the type is always followed by `?`.

The tokens of a translated type, including the `?`, have the C# type as their counterpart. When the C# type is not written, as with `var` or a target-typed `new()`, the counterpart is the `var` keyword or the `new()` expression.

C# integer arithmetic either wraps around on overflow (unchecked context) or throws `OverflowException` (checked context). In Dafny, an operation on the Dafny type of an integer type, such as `int32`, with a result out of range is a verification error. This is intended: the toolchain reports a possible overflow in both contexts. The same applies to conversions between integer types (see the [Expressions](#expressions) section), except for the casts written in an `unchecked` expression, which truncate as in C# (see the [Checked and Unchecked Expressions](#checked-and-unchecked-expressions) section).

Type arguments are translated with their nullable annotations. Dafny type parameters of classes and traits are invariant, so `t_xxx<t_yyy>` and `t_xxx<t_yyy?>` are different types, while C# only reports a warning when converting `List<Foo>` to `List<Foo?>`. For this reason, a conversion between two types whose type arguments differ only in their nullable annotations, at any depth, is not supported (see the [Expressions](#expressions) section).

### Strings

`System.String` is a class declared in the [CAWD framework](#cawd-framework). `string` is translated as any class declared in the framework: to the hash of `T:System.String` with the `t_` prefix, followed by `?` if the type can be `null` (see the [Types](#types) section). Its members have the Dafny names given by the [Identifiers](#identifiers) section.

The translation relies on the following declarations of the framework, whose content is specified in the [CAWD Framework specification](CAWD-Framework-Specifications.md):
+ The `StringLiteral` function, with one parameter of type `seq<char16>`, which returns the string, not `null`, whose characters are the elements of the sequence. It is used to translate string constants (see the [Constants](#constants) section).
+ The following framework functions of `System.String` (see the [Framework Function Call](#framework-function-call) section), used to translate operators, element accesses, interpolated strings and ranges: `op_Equality(System.String,System.String)`, `op_Inequality(System.String,System.String)`, `Concat(System.String,System.String)`, `get_Chars(System.Int32)`, `get_Length`, `Substring(System.Int32)` and `Substring(System.Int32,System.Int32)`.

Other members of `System.String` can be called if the framework declares them, as for any class declared in the framework.

An element access on a string, `<<string>>[<<index>>]`, is a call of the framework function `get_Chars(System.Int32)` (see the [Element Access](#element-access) section). *index* can be an index from the end, `^<<k>>`, and *string* can be followed by a range instead of an index, as specified in the [Ranges and Indices From the End](#ranges-and-indices-from-the-end) section.

A conversion from `string` to another type, such as `object` or an interface that `System.String` implements, is not supported, even if the framework declares that type as a base of `System.String`. `string` is not supported as a type argument for a type parameter with the `class` constraint. Both restrictions prevent comparing strings by reference (see the [Binary Operators](#binary-operators) section): the framework builds strings with functions, and a Dafny function returns the same reference for the same arguments, so two strings with the same characters always have the same reference in Dafny, while in C# they usually don't.

The following is informative. The framework represents a string as an immutable object, whose characters are a `seq<char16>` stored in a `const` field, and declares its members as functions whose bodies or postconditions give their results in terms of these characters. This has the following consequences:
+ A `string` type can be `null`, as in C#, which a Dafny `string` or `seq` cannot.
+ A `const` field needs no `reads` clause, and the frame clause of methods doesn't apply to it (see the [Frame](#frame) section): what Dafny knows about a string is kept across calls.
+ Calls of framework functions are expressions, and can be used in contracts. For example, Dafny can prove that `s.Substring(0, 3) == prefix` holds after `s = prefix + suffix` if `prefix.Length == 3`.
+ The exceptions that a `System.String` method throws for invalid arguments, such as the `ArgumentOutOfRangeException` of `Substring`, are preconditions of the framework function, as with the translation of `throw` (see the [Throw Statement](#throw-statement) section). Dafny reports an error at each call where it cannot prove them.
+ Members whose result depends on the current culture, such as `ToUpper()` or `StartsWith(string)` without a `StringComparison`, can be declared, but Dafny then knows little of their result beyond its type.
+ The members that take a `System.StringComparison`, such as `StartsWith(string, StringComparison)`, are framework functions whose result is specified for `StringComparison.Ordinal` and only partly for the other comparisons (see the Requirements of the Translation Library section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). A `StringComparison` argument is an enum constant, translated as its numeric value (see the [Enums](#enums) section).

#### Interpolated Strings

```text
$"<<part1>><<part2>>...<<partN>>"
```

The pattern stands for all the forms of interpolated strings, including verbatim (`$@"..."`) and raw (`$"""..."""`) ones. Each *part* is a text, or a hole `{<<expression>>}`. An interpolated string whose value is a constant, such as `$"{Prefix}{Suffix}"` with `const string` holes, is a constant (see the [Constants](#constants) section). Otherwise:
+ The interpolated string must be converted to `string`, as given by the semantic model. A conversion to `FormattableString`, `IFormattable` or an interpolated string handler is not supported.
+ The *expression* of each hole must have the type `string`, `char` or an integer type other than `nint` and `nuint`, and the hole must have no alignment and no format, as in `{x,10}` or `{x:X2}`.

The interpolated string is then translated as the expression `<<part1>> + <<part2>> + ... + <<partN>>`, evaluated from left to right, where a text is a string constant and a hole is translated as follows, with the `+` operator on strings (see the [Binary Operators](#binary-operators) section):
+ A hole of type `string` is its *expression*.
+ A hole of type `char` is `StringLiteral([<<expression>>])`, the string of the character: C# formats a character as itself, whatever the culture.
+ A hole of an integer type is `IntegerText(<<expression>> as int)`, where `IntegerText` is a function declared in the [CAWD framework](#cawd-framework). C# formats an integer with the current culture and the default format: the text of a non-negative value is its ASCII digits in base 10, without group separators, in every culture, and that of a negative value is the digits of its absolute value after the negative sign of the culture, which the framework doesn't specify.

Consecutive texts are first joined into one text, such as the text of an escaped brace and the text that follows it. If there is a single part, which is a hole, the translation is `"" + <<hole>>`, so that a `null` value gives `""`, as in C#.

The following is informative. C# formats a `null` hole as `""`, and so does the `Concat` function of the framework. The translation therefore gives the same string as C#, and Dafny knows its characters, as for a concatenation, except for the sign of a negative integer. `IntegerText` is a function: it gives the same text for the same value, even if the current culture changes between two evaluations, which C# doesn't guarantee for a negative value. A hole of type `bool`, of an enum type or of a floating-point type is not supported.

Counterparts (see the [Token Mapping](#token-mapping) section): the translation of each text has the text as its counterpart, the `+` operators and the tokens of the calls of `Concat` added between parts have the `$"` that begins the interpolated string as their counterpart, the tokens added around the *expression* of a hole of type `char` or of an integer type have the *expression* as their counterpart, and each hole is translated with the usual rules.

### Arrays

A single-dimensional array type `<<elementType>>[]` is translated to the Dafny array type `array<<<elementType>>>`, where *elementType* is translated as specified in the [Types](#types) section, including its `?`. If the array type can be `null`, according to the same rule as a class type, it is translated to `array?<<<elementType>>>`: Dafny writes the `?` of an array type before its element type, as for a generic class. For example, `Foo?[]?` is translated to `array?<t_xxx?>`, where `xxx` stands for a hash. An array of arrays, such as `int[][]`, is an array whose element type is an array type.

Multidimensional arrays, such as `int[,]`, are not supported.

The tokens of a translated array type have the C# type as their counterpart.

#### Array Conversions

The only supported conversions to or from an array type are the identity conversion and the conversion of `null` (see the [Expressions](#expressions) section). This excludes:
+ The conversion of an array to `System.Array`, `object` or an interface, such as `IEnumerable<T>` or `IList<T>`. A Dafny array is not a class and cannot implement a trait.
+ Array covariance, such as the conversion of `string[]` to `object[]`. Dafny arrays are invariant, and C# checks the stores of a covariant array at runtime.
+ A conversion between array types whose element types differ only in their nullable annotations, at any depth, such as from `Foo[]` to `Foo?[]`, for the reason given for type arguments in the [Types](#types) section.

The exception is an argument of a framework function (see the [Framework Function Call](#framework-function-call) section) whose type is an array of a reference type that cannot be `null`, passed to a parameter whose type is an array of the same type that can be, without `ref`, `out` or `in`, such as a `string[]` passed to the `string?[]` parameter of `string.Join(char, string?[])`. A framework function cannot modify the array, so it cannot store `null` in it, and the conversion is safe. The array is copied, since Dafny arrays are invariant:

```text
var <<source>>: <<sourceType>> := <<argument>>;
var <<copy>>: <<type>> := new <<elementType>>[<<source>>.Length](i requires 0 <= i < <<source>>.Length reads <<source>> => <<source>>[i]);
```

*source* and *copy* are temporary variables (see the [Call Hoisting](#call-hoisting) section), *sourceType* and *type* are the types of the argument and of the parameter, translated as specified in the [Types](#types) section, *elementType* is the element type of the parameter, and `<<copy>>` replaces the argument. Dafny knows that the copy has the elements of the array. The call can then not be used where hoisting is not possible, such as in a condition of a contract. The tokens added have the argument as their counterpart.

#### Array Length

The `Length` property of an array, of the form `<<array>>.Length`, is translated to:

```text
ArrayLength(<<array>>)
```

`ArrayLength` is a function declared in the [CAWD framework](#cawd-framework), with a type parameter `T` and one parameter of type `array<T>`, which returns the length of the array as an `int32`. The call is an expression, as for a framework function (see the [Framework Function Call](#framework-function-call) section): it is not hoisted, and can be used in a condition of a contract. Other members of arrays, such as `LongLength`, `Rank` or `Clone()`, are not supported. The methods of `System.Array`, such as `Array.IndexOf`, can be called if the framework declares them, as static methods with parameters of array types.

`ArrayLength` and the parentheses have `Length` as their counterpart.

The following is informative. The length of a Dafny array is an `int`, with no upper bound. The framework declares `ArrayLength` with a postcondition that gives the length as an `int32`, so that Dafny doesn't report an overflow at each use. Arrays are created only by the translated code, with `int32` sizes, so their lengths are always in the range of `int32`. The length of an array never changes, so Dafny keeps it across calls, unlike its elements, which a call can modify (see the [Frame](#frame) section). If *array* can be `null`, Dafny reports an error if it cannot prove that it is not `null`.

#### Array Element Access

```text
<<array>>[<<index>>]
```

Translation result:

```text
<<array>>[<<index>>]
```

*array* is an expression of an array type, and *index* an expression of an integer type, after the conversions applied by C#. A single index is supported. An index from the end, such as `a[^1]`, and a range, such as `a[1..3]`, are translated as specified in the [Ranges and Indices From the End](#ranges-and-indices-from-the-end) section.

An element access is an expression. It reads the heap, as a field access, and follows the same rules for hoisting (see the [Order of Evaluation](#order-of-evaluation) section). It can be used in a condition of a contract, and as the target of an assignment (see the [Expression Statement](#expression-statement) section).

The following is informative. Dafny reports an error if it cannot prove that *index* is in the range of the array, where C# throws `IndexOutOfRangeException`, and if *array* can be `null`.

Counterparts (see the [Token Mapping](#token-mapping) section): the brackets have the C# brackets as their counterpart.

#### Array Creation

An array creation has one of the following patterns:

```text
new <<elementType>>[<<size>>]
```

```text
new <<elementType>>[<<size>>] { <<elements>> }
```

The second pattern also stands for its other forms: `new <<elementType>>[] { <<elements>> }`, `new[] { <<elements>> }`, an array initializer `{ <<elements>> }` in a declaration, and a collection expression `[<<elements>>]` whose type is an array type. In all forms, *elementType* is obtained from the semantic model.

Translation results:

```text
new <<elementType>>[<<size>>]
```

```text
new <<elementType>>[<<count>>][<<elements>>]
```

*elementType* is translated as specified in the [Types](#types) section. *size* is an expression of an integer type. In the second pattern, *count* is the number of elements, in decimal, and *size*, if written, must be a constant equal to it, as C# requires. *elements* are expressions, separated by `, `. A collection expression that contains a spread element is translated as specified below. An empty collection expression `[]` is translated to `new <<elementType>>[0]`.

An array creation is a creation: it is translated in place in a direct position, and hoisted elsewhere (see the [Calls and Creations](#calls-and-creations) section). Calls and creations in *size* and *elements* are hoisted before it.

In the first pattern, the elements of the array get the default value of *elementType*, as in C#. *elementType* must not be a type parameter type, which has no default value in Dafny.

The following is informative:
+ Dafny reports an error if it cannot prove that *size* is not negative, where C# throws `OverflowException`.
+ If *elementType* is a type that cannot be `null`, such as `Foo` in a nullable-enabled context, the elements of a C# array created with the first pattern are `null` nonetheless, although its type says they are not. Dafny has no default value for such a type, and reports an error unless it can prove that *size* is zero. To create such an array, the code can use an element type that can be `null`, such as `Foo?[]`, or the second pattern.

Counterparts (see the [Token Mapping](#token-mapping) section): `new`, the brackets, *count* and the second pair of brackets have the C# creation as their counterpart, or the `{` or `[` that begins the elements for the forms without `new`.

#### Array From Sequence

An array is created from a sequence, a temporary variable `<<sequence>>` of type `seq<<<elementType>>>`, with the following translation result:

```text
new <<elementType>>[|<<sequence>>|](i requires 0 <= i < |<<sequence>>| => <<sequence>>[i])
```

The new array has the elements of the sequence, in order. `i` cannot clash with a translated C# name, since all of them are hashed. This creation is hoisted, as any creation (see the [Calls and Creations](#calls-and-creations) section).

The following is informative. Dafny cannot prove that the length of the new array is in the range of `int32` unless the sequence is short enough, which is the case for a sequence built from arrays and collections, whose lengths are bounded (see the [Array Length](#array-length) section). Dafny reports an error otherwise, where C# would throw `OutOfMemoryException` or `OverflowException`.

#### Spread Elements

A collection expression `[<<element1>>, ..., <<elementN>>]` can contain spread elements, `..<<source>>`, where *source* is an expression of an array type or of a framework collection, a class or a structure declared in the framework with an `Elements` function (see the [Foreach Statement](#foreach-statement) section), or a LINQ chain (see the [LINQ](#linq) section). The elements of the collection are the elements of the expression, in order, where each spread element stands for the elements of its *source*, in order, as in C#.

If the type of the collection expression is an array type, the elements and the sources are evaluated in order, each hoisted as needed, and the sequence of the elements is evaluated into a temporary variable:

```text
var <<temporary>>: seq<<<elementType>>> := <<part1>> + ... + <<partN>>;
```

Each *part* is `[<<element>>]` for an element, `<<source>>[..]` for a spread element of an array type, which gives the sequence of its elements, and `<<source>>.Elements()` for a spread element of a framework collection, and the sequence of the chain for a LINQ chain. The array is then created from the sequence, as specified in the [Array From Sequence](#array-from-sequence) section.

If the type of the collection expression is a readonly structure that the framework manifest lists as a collection, such as `ImmutableArray<T>`, the framework declares in its datatype a static function with the fixed name `FromElements`, with one parameter of type `seq<<<elementType>>>`, which returns the collection with these elements, in order, and has no precondition. The collection expression, with or without spread elements, is then translated to the expression:

```text
<<#structure>><<typeArguments>>.FromElements(<<part1>> + ... + <<partN>>)
```

Here `<<#structure>>` is the translated structure type, *typeArguments* its type arguments, and each *part* is as above, or `[]` alone for an empty collection expression. Since a structure is a value, this is not a creation: it is translated in place, and can be used in a condition of a contract. It reads no mutable state if its parts don't, so that it can be used in a lambda (see the [Lambda Expression](#lambda-expression) section).

If the type of the collection expression is a class, it is translated as specified in the [Object and Collection Initializers](#object-and-collection-initializers) section, where each spread element is translated as the statement `foreach (var <<item>> in <<source>>) <<temporary>>.Add(<<item>>);`, as specified in the [Foreach Statement](#foreach-statement) section, except that the iteration variable *item* is a temporary variable (see the [Temporary Variables](#temporary-variables) section) instead of a hashed local variable.

The following is informative. For an array type, a spread element of an array type reads the elements of *source* when the collection is created, as in C#, since Dafny evaluates `<<source>>[..]` at that point.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added for a spread element have `..` as their counterpart, and the other added tokens have the `[` that begins the collection expression.

### Spans

`System.ReadOnlySpan<T>` is a `ref struct`: a view over memory that something else owns, an array, the characters of a string, the elements of an `ImmutableArray<T>`, or a buffer that the compiler creates for a collection expression or for the arguments of a `params` parameter. `System.Span<T>` is a `ref struct` that can also write to the memory it views, which is an array, or a buffer that `stackalloc` or a collection expression creates. They are the only ref structs that are supported. The other ref structs of .NET, such as `Utf8JsonReader`, and the ref structs of the compilation are not supported (`UnsupportedSymbolKind`).

The language rules of ref structs make a span a value: it cannot be a field of a class or of a structure that is not a ref struct, an element of an array, a type argument, a variable captured by a lambda or a local function, or a variable of an `async` method used across an `await`. It is only a local variable, a parameter or a return value. A span therefore needs no object identity, and is translated to a Dafny datatype. The memory it views can change, however, when it is an array that the code modifies through another reference, as in `ReadOnlySpan<int> s = a; a[0] = 5;`, after which `s[0]` is `5`. The translation represents this aliasing: a span over an array reads its elements from the array, and Dafny knows that a write to the array changes them.

#### Span Type

The framework declares `ReadOnlySpan<T>` in a Dafny model (see the Requirements of the Translation Library section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)), as a readonly structure with invariants (see the [Invariants](#invariants) section):

```text
datatype <<#name>><T> = <<#default>> | SpanOverSequence(Items: seq<T>) | SpanOverArray(Array: array<T>, Start: int, Count: int)
{
    predicate Valid() { ... }
    function Objects(): set<object> { ... }
    ...
}

type e_<<#hash>><T> = x: <<#name>><T> | x.Valid() witness <<#default>>
```

Here `<<#name>>` is the hash of ``T:System.ReadOnlySpan`1`` with the `x_` prefix, `<<#default>>` the same hash with the `y_` prefix, which is the default value, an empty span, and `e_<<#hash>>` the same hash with the `e_` prefix. The constructors `SpanOverSequence` and `SpanOverArray` have fixed names: a span over a sequence has the elements of `Items`, and a span over an array has the `Count` elements of `Array` from the index `Start`. `Valid()` states that the range of a span over an array is in the array, and that a span has fewer than 2<sup>31</sup> elements. It reads no mutable state, since the length of an array never changes. `Objects()` is the set of the objects whose state the elements depend on: `{Array}` for a span over an array, and the empty set otherwise.

`ReadOnlySpan<T>` is translated to `e_<<#hash>><<<elementType>>>`, where *elementType* is `T` translated as specified in the [Types](#types) section, wherever the C# type appears, as for a structure with invariants. Every value of the type is therefore valid, and the framework functions of the span, which require `Valid()`, can be called on it. Static functions are called on the datatype, `<<#name>><<<elementType>>>`.

The framework declares `Span<T>` in a Dafny model in the same way, as a readonly structure with invariants, whose memory is always an array:

```text
datatype <<#writableName>><T> = <<#writableDefault>> | WritableSpan(Array: array<T>, Start: int, Count: int)
{
    predicate Valid() { ... }
    function Objects(): set<object> { ... }
    ...
}

type e_<<#writableHash>><T> = x: <<#writableName>><T> | x.Valid() witness <<#writableDefault>>
```

Here `<<#writableName>>`, `<<#writableDefault>>` and `e_<<#writableHash>>` are the hash of ``T:System.Span`1`` with the `x_`, `y_` and `e_` prefixes. The constructor `WritableSpan` has a fixed name, different from `SpanOverArray` since both datatypes are in the same Dafny module, and the same fields: the span has the `Count` elements of `Array` from the index `Start`. `Valid()` and `Objects()` are as for `ReadOnlySpan<T>`. `Span<T>` is translated to `e_<<#writableHash>><<<elementType>>>`, as `ReadOnlySpan<T>` is.

A span of either type is a framework collection (see the [Foreach Statement](#foreach-statement) section), whose `Elements` function reads `Objects()`, so that its result changes when the array changes. The manifest lists it as a collection whose `Elements` function reads mutable state: a lambda cannot read the elements of a span, as it cannot read the elements of an array (see the [Lambda Expression](#lambda-expression) section).

The following is informative:
+ The datatype holds the array, not a copy of its elements. After a call, which can modify any object (see the [Frame](#frame) section), Dafny knows nothing of the elements of a span over an array, as for the array itself, but it still knows its length, and it still knows the elements of a span over a sequence, which never change.
+ A span over a sequence, the representation of the spans created from strings, from `ImmutableArray<T>` values, from collection expressions and from the arguments of `params` parameters, is exact: C# cannot modify the memory that these spans view, except through unsafe code, which is not supported.
+ The prototype that validated this representation, with Dafny 4.11, is described in C-Sharp-V/CawdTranslation#42. Dafny doesn't allow a `newtype` based on a datatype, so the validity is stated with a subset type, as for the invariants of a structure. The representation of `Span<T>` was validated in the same way for C-Sharp-V/CawdTranslation#44, including writes through a span and through a slice of it, seen through the array and through a `ReadOnlySpan<T>` converted from the span.
+ A `Span<T>` has no representation over a sequence: C# creates it only over memory that can be written, and a buffer of `stackalloc` or of a collection expression is translated as a new array.

#### Span Creation

A span is created by one of the following. The translation result is an expression, translated in place and not hoisted, which can be used in a condition of a contract:
+ An implicit span conversion, from an array `T[]` to `ReadOnlySpan<T>`, or from `string` to `ReadOnlySpan<char>`. C# 14 applies these conversions without a user-defined operator, including to the receiver of an extension method, as in `array.ContainsAnyExcept(0)`. The array or the string can be `null`, which gives the default value, an empty span, as in C#. The framework declares the static functions `FromArray` and `FromString`, with fixed names:

  ```text
  <<#name>><<<elementType>>>.FromArray(<<array>>)
  ```

  ```text
  <<#name>><char16>.FromString(<<string>>)
  ```

+ A call of an `AsSpan` method that the framework declares as a framework function, such as `MemoryExtensions.AsSpan(System.String)` and `ImmutableArray<T>.AsSpan()`, translated as any framework function call (see the [Framework Function Call](#framework-function-call) section).
+ A collection expression whose type is `ReadOnlySpan<T>`, such as `ReadOnlySpan<int> s = [1, 2, 3];`, translated as for a readonly structure that is a collection, with the static function `FromElements` (see the [Spread Elements](#spread-elements) section). Its result is a span over a sequence.
+ The arguments of a `params ReadOnlySpan<T>` parameter given separately, as in `M(1, 2, 3)`, translated in the same way, since C# gives them as a collection expression: `<<#name>><<<elementType>>>.FromElements([<<argument1>>] + ... + [<<argumentN>>])`, or `<<#name>><<<elementType>>>.FromElements([])` when there is none. An array or a span passed directly is an ordinary argument, converted as specified above if it is an array.
+ The default value, `default` or `new ReadOnlySpan<T>()`, translated to `<<#default>>`.
+ A slice, `Slice(start)`, `Slice(start, length)` or a range (see the [Ranges and Indices From the End](#ranges-and-indices-from-the-end) section), which gives a span over the same memory.

A `Span<T>` is created in the same way, by an implicit span conversion from an array `T[]`, translated to `<<#writableName>><<<elementType>>>.FromArray(<<array>>)`, by a call of an `AsSpan` method that the framework declares as a framework function, such as ``MemoryExtensions.AsSpan``1(``0[],System.Int32,System.Int32)``, by its default value, `default` or `new Span<T>()`, translated to `<<#writableDefault>>`, or by a slice or a range. The implicit span conversion from `Span<T>` to `ReadOnlySpan<T>`, which C# applies without a user-defined operator, is translated to `<<span>>.AsReadOnly()`, a framework function with a fixed name that gives a span over the same array, or the default value for the default value. These are expressions, translated in place.

The following create a `Span<T>` over a new buffer, translated as the creation of an array (see the [Array Creation](#array-creation) section), with the implicit span conversion from the array. As any creation, they are hoisted, and cannot be used in a condition (see the [Call Hoisting](#call-hoisting) section):
+ `stackalloc <<elementType>>[<<length>>]`, whose elements are the default value of the element type, as `new <<elementType>>[<<length>>]`.
+ `stackalloc <<elementType>>[] { <<element1>>, ..., <<elementN>> }`, `stackalloc[] { ... }` and `stackalloc <<elementType>>[<<length>>] { ... }`, as the array creations with the same elements.
+ A collection expression whose type is `Span<T>`, such as `Span<int> s = [1, 2, 3];`, as a collection expression of type `T[]` (see the [Spread Elements](#spread-elements) section).

Other creations are not supported: the constructors of `ReadOnlySpan<T>` and `Span<T>` that take an array and a range or a reference, the arguments of a `params Span<T>` parameter (`UnsupportedParameterModifier`), and `stackalloc` converted to a pointer, which is unsafe code. A conversion between spans of different element types, such as the covariant conversion from `ReadOnlySpan<string>` to `ReadOnlySpan<object>` that C# 14 allows, is not supported (`VarianceConversion`).

#### Span Members

The members of `ReadOnlySpan<T>` that can be used are those that the framework declares, as for any type declared in the framework. The translation relies on the framework functions `get_Length`, `get_IsEmpty`, `get_Item(System.Int32)`, `Slice(System.Int32)` and `Slice(System.Int32,System.Int32)`, and on the method `ToArray`:
+ `get_Length` and `get_IsEmpty` read no mutable state: the length of a span never changes, even for a span over an array. They can be used in lambdas and in conditions.
+ `get_Item(System.Int32)` reads `Objects()`, and an index out of range, for which C# throws `IndexOutOfRangeException`, is a precondition. An element access `<<span>>[<<index>>]` is translated as specified in the [Element Access](#element-access) section. The indexer of `ReadOnlySpan<T>` returns a `ref readonly` value, which is read as a value: code that takes its reference, as in `ref readonly int r = ref s[0];`, is not supported.
+ `Slice` reads no mutable state, and arguments out of range, for which C# throws `ArgumentOutOfRangeException`, are preconditions.
+ `ToArray` is a method that creates an array with the elements of the span, translated as a creation (see the [Calls and Creations](#calls-and-creations) section).

`Span<T>` has the same framework functions and the same method, with the same rules, and the following:
+ The indexer of `Span<T>` returns a `ref` value: an element access is read as for `ReadOnlySpan<T>`, and it can also be the target of an assignment, a compound assignment, an increment or a decrement, which writes the array. The write is translated to a call of the method `SetItem`, with a fixed name, as a statement: `<<span>>.SetItem(<<index>>, <<value>>);`, where *value* is the assigned value, or the result of the operation on the element read with `get_Item` for a compound assignment, an increment or a decrement. Its precondition is that the index is in the span, for which C# throws `IndexOutOfRangeException`, and its postconditions state that the element of the array at `Start + <<index>>` is *value*, and that the other elements of the array don't change. Code that takes the reference, as in `ref int r = ref s[0];`, is not supported.
+ `AsReadOnly` reads no mutable state.

The extension methods of `MemoryExtensions` that take a `ReadOnlySpan<T>` as their first parameter, such as `ContainsAnyExcept` and `SequenceEqual`, can be called if the framework declares them, as static methods or framework functions of `MemoryExtensions`. Methods of other types that take or return a span, such as `string.Join(System.String,System.ReadOnlySpan{System.String})`, are declared by the framework as its other members, and so are the members of external types that use spans (see the [External Types](#external-types) section).

The equality operators `==` and `!=` of `ReadOnlySpan<T>` and `Span<T>` compare the memory that the spans view, not their elements, and the representation of a span over a sequence doesn't keep that memory. They are not supported (`UnsupportedOperator`). `GetEnumerator`, `GetPinnableReference`, `CopyTo`, `TryCopyTo`, `ToString` and `Equals` are not supported either, unless the framework declares them.

#### Spans in Parameters and Variables

A parameter, a local variable or a return value of type `ReadOnlySpan<T>` or `Span<T>` is translated as any value of a structure with invariants. A `params ReadOnlySpan<T>` parameter is translated as a parameter of that type (see the [Parameters](#parameters) section). The `scoped` modifier of a parameter or a local variable of a span type is ignored: it only restricts where C# lets the span escape, which the translation doesn't need to represent.

A `foreach` statement over a span reads each element when the loop reaches it, as for an array, so that a change of the array in *body* is visible (see the [Foreach Statement](#foreach-statement) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added for an implicit span conversion have the converted expression as their counterpart, the tokens added for the arguments of a `params` parameter have the call as their counterpart, and the tokens added for a default value have the `default` or `new` expression.

### Enums

```text
<<modifiers>> enum <<name>> : <<underlyingType>> { <<members>> }
```

*modifiers*: access modifiers are ignored, others are unsupported. The `System.FlagsAttribute` attribute is ignored, and so are the other attributes listed in the [Attributes](#attributes) section.

*underlyingType* is obtained from the semantic model, and is `int` if it is not written. It is translated as specified in the [Types](#types) section.

*members*: they give no Dafny code. The value of each member is obtained from the semantic model, and each use of a member is a constant (see the [Constants](#constants) section).

An enum is translated into its own `DafnyFile`, whose name is based on the hash of the enum with the `u_` prefix. Translation result:

```text
newtype <<#name>> = <<underlyingType>>
```

Here `<<#name>>` is the hash of the enum with the `u_` prefix. An enum type is translated to this name.

An enum value can be any value of the underlying type, as in C#, including values that are not members.

Expressions of an enum type are translated as follows:
+ A constant, such as a member `Color.Red`, is translated to its numeric value, as for an integer type (see the [Constants](#constants) section).
+ `==`, `!=`, `<`, `<=`, `>` and `>=` with operands of the same enum type are translated as for integer types (see the [Binary Operators](#binary-operators) section).
+ `+` with an operand of the enum type and an operand of the underlying type, and `-` with a left operand of the enum type and a right operand of the underlying type, give the enum type. The operand of the underlying type is converted, with `(<<operand>> as <<#name>>)`, since Dafny requires both operands of an operator to have the same type.
+ `-` with two operands of the enum type gives the underlying type: `((<<left>> - <<right>>) as <<underlyingType>>)`.
+ Increments, decrements and the compound assignments `+=` and `-=` follow the rules above (see the [Expression Statement](#expression-statement) section).
+ A cast between an enum type and an integer type, or between two enum types, is translated as specified in the [Cast Expression](#cast-expression) section.
+ For an enum with the `System.FlagsAttribute` attribute, the bitwise operators `&`, `|` and `^` with two operands of the enum type, the unary operator `~`, the compound assignments `&=`, `|=` and `^=`, and `<<x>>.HasFlag(<<y>>)`, are translated as specified in the [Bitwise Operators on Enums](#bitwise-operators-on-enums) section. Bitwise operators on other enums are not supported.
+ `System.Enum.IsDefined(typeof(<<enum>>), <<value>>)` and `System.Enum.IsDefined<<<enum>>>(<<value>>)`, where *enum* is an enum type, not a type parameter, and *value* has the type *enum*, are translated to `(<<value>> == <<c1>> || ... || <<value>> == <<cN>>)`, where *c1* to *cN* are the distinct values of the members of *enum*, in increasing order, or to `false` if *enum* has no member. *value* is written several times, which is equivalent to evaluating it once, since its calls and creations are hoisted. The translation is an expression, translated in place, which can be used in a condition of a contract. `System.Enum` doesn't need to be declared in the framework, and the rule on symbols with no source doesn't apply to these calls. The tokens of the translation have the call as their counterpart, except for the translated *value*.

The methods of enums, such as `ToString()` or `Enum.Parse`, are not supported unless the framework declares them, except `HasFlag` and `Enum.IsDefined`, as specified above.

The default value of an enum is `0` (see the [Fields](#fields) section).

The following is informative. Dafny reports an error if an operation gives a value out of the range of the underlying type, as for an overflow.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result have the enum name as their counterpart, except *underlyingType*, which has the C# underlying type, or the enum name if it is not written.

#### Bitwise Operators on Enums

The bitwise operators on an enum with the `System.FlagsAttribute` attribute are translated to calls of functions of the framework, whose names are fixed and not hashed. For each integer type *T* of the following list, the framework declares four functions, where *t* is the Dafny name of *T*: `int8`, `uint8`, `int16`, `uint16`, `int32`, `uint32`, `int64` or `uint64` (see the [Types](#types) section).

```text
function BitAnd_<<t>>(x: <<t>>, y: <<t>>): <<t>>
function BitOr_<<t>>(x: <<t>>, y: <<t>>): <<t>>
function BitXor_<<t>>(x: <<t>>, y: <<t>>): <<t>>
function BitNot_<<t>>(x: <<t>>): <<t>>
```

Each function gives the result of the C# operator `&`, `|`, `^` or `~` on *T*, computed on the two's complement representation of its operands in the number of bits of *T*. The functions read no mutable state, have no precondition, and can be used in lambdas and contracts. These are the underlying types that C# allows for an enum.

With *u* the translated underlying type of the enum and `<<#enum>>` the translated enum type, the translation results are:

| C# | Translation result |
| -- | ------------------ |
| `<<x>> & <<y>>` | `(BitAnd_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) as <<#enum>>)` |
| `<<x>> \| <<y>>` | `(BitOr_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) as <<#enum>>)` |
| `<<x>> ^ <<y>>` | `(BitXor_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) as <<#enum>>)` |
| `~<<x>>` | `(BitNot_<<u>>(<<x>> as <<u>>) as <<#enum>>)` |
| `<<x>>.HasFlag(<<y>>)` | `(BitAnd_<<u>>(<<x>> as <<u>>, <<y>> as <<u>>) == (<<y>> as <<u>>))` |

*x* and *y* must have the type of the enum. For `HasFlag`, whose parameter has the type `System.Enum`, the argument must have the type of the enum of *x* before its conversion to `System.Enum`: C# throws `ArgumentException` for an argument of another type. *y* is written twice for `HasFlag`, which is equivalent to evaluating it once, since its calls and creations are hoisted. A compound assignment `<<target>> &= <<value>>`, `|=` or `^=` is translated as an expression statement (see the [Expression Statement](#expression-statement) section), with `<<target>> := ` followed by the translation of `<<target>> & <<value>>`, `|` or `^`. The translations are expressions, translated in place, which can be used in a condition of a contract. A constant expression, such as the value `Getter | Setter` of a member, is a constant (see the [Constants](#constants) section).

The following is informative. Converting between an enum and its underlying type, which is the same `newtype` base in Dafny, never fails, and the functions are total, so these translations give no proof obligation. The framework computes the result through bitvector types, and Dafny can reason about the result of a function from its body.

Counterparts (see the [Token Mapping](#token-mapping) section): the name of the function, its parentheses, the `,` and the conversions have the C# operator, or `HasFlag`, as their counterpart. For `HasFlag`, `==` and the second conversion of *y* have `HasFlag` as their counterpart.

### Tuples

A tuple type `(<<type1>>, ..., <<typeN>>)`, including when written `ValueTuple<...>`, is translated to the Dafny tuple type `(<<type1>>, ..., <<typeN>>)`, each type being translated as specified in the [Types](#types) section. The number of elements must be between 2 and 7. Element names, such as in `(int Count, string Name)`, are ignored.

The following expressions are supported:
+ A tuple literal `(<<element1>>, ..., <<elementN>>)` is translated to `(<<element1>>, ..., <<elementN>>)`. Element names are ignored. Calls and creations in the elements are hoisted, as in any expression.
+ An element access, `<<tuple>>.Item<<i>>` or `<<tuple>>.<<elementName>>`, is translated to `<<tuple>>.<<i - 1>>`: Dafny numbers the elements from 0.
+ `==` and `!=` with tuple operands compare the elements one by one, as in C#. `<<left>> == <<right>>` is translated to `(<<equality1>> && ... && <<equalityN>>)`, where *equality* is the translation of `<<left>>.Item<<i>> == <<right>>.Item<<i>>` according to the types of the elements, as specified in the [Binary Operators](#binary-operators) section. Elements of type `float` or `double` are compared with `FloatEqual` (see the [Floating Point](#floating-point) section). If the elements have different types, each element is converted as C# converts the operands of `==`: to the common integer type for elements of different integer types (see the [Expressions](#expressions) section), and to the nullable value type for an element compared with an element of a nullable value type, as `HasValue(<<element>>)`. The values of nullable elements, and the elements of nested tuples, are compared in the same way, whether their types are the same or not. Elements of other different types are not supported, nor are elements of a delegate type (`FunctionComparison`), even if one of them is `null`. `!=` is translated to `!` followed by the translation of `==`. *left* and *right* are written several times, which is equivalent to evaluating them once, since their calls and creations are hoisted.
+ `==` and `!=` with an operand of a nullable tuple type, such as `(int, int)?`, are translated as for any nullable value type (see the [Nullable Value Types](#nullable-value-types) section), where *equality* is the comparison of the tuples specified above. An operand of a tuple type is translated to `HasValue(<<operand>>)`, whether it is on the left or on the right: `null` is different from any tuple.
+ In a comparison of tuples, an element `null` of a tuple literal to which C# gives no type is compared as `null` with a value of a nullable value type: the comparison is translated to `<<element>>.NoValue?`, where *element* is the other element, or to `true` if the other element is also `null` without type. Any other `null` of a nullable value type, including in a default value, is written with its type, as `Nullable<<<type>>>.NoValue`, since Dafny cannot infer it.

An element of a tuple cannot be assigned: `ValueTuple` is a mutable structure, and mutable structures are not supported (see the [Readonly Structures](#readonly-structures) section).

#### Deconstruction

A deconstruction has one of the following forms:

```text
var (<<name1>>, ..., <<nameN>>) = <<value>>;
```

```text
(<<target1>>, ..., <<targetN>>) = <<value>>;
```

In the second form, each target is a declaration `<<type>> <<name>>`, an existing local variable, or a discard `_`. A target can itself be a nested deconstruction, such as `var (a, (b, c)) = t;`.

*value* must have a tuple type, the type of a record or a readonly record structure with positional parameters (see the [Records](#records) and [Readonly Structures](#readonly-structures) sections), or `KeyValuePair<TKey, TValue>`, whose elements are `Key` and `Value`. Other types, whose deconstruction calls a `Deconstruct` method, are not supported.

Translation result:

```text
var <<temporary>>: <<type>> := <<value>>;
<<assignment1>>
...
<<assignmentN>>
```

Here *temporary* is a temporary variable (see the [Temporary Variables](#temporary-variables) section), and *type* is the type of *value*. Each *assignment* is `var <<#name>>: <<elementType>> := <<element>>;` for a declaration, `<<#name>> := <<element>>;` for an existing variable, and nothing for a discard. For a tuple, *element* is `<<temporary>>.<<i - 1>>`. For a `KeyValuePair<TKey, TValue>`, *element* is the call of the framework function `get_Key` or `get_Value`, `<<temporary>>.<<#name>>()`. For a record or a readonly record structure, *element* is a read of the corresponding positional property of `<<temporary>>`, including a property that the record declares (see the [Redeclared Positional Properties](#redeclared-positional-properties) section), as specified in the [Property Access](#property-access) section. A nested deconstruction is translated in the same way, with *element* as its value.

A `foreach` statement can deconstruct its elements, as in `foreach (var (key, value) in pairs)`: the iteration variable is then a temporary variable, deconstructed at the beginning of each iteration (see the [Foreach Statement](#foreach-statement) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the declaration of *temporary* has *value* as its counterpart, apart from the translated *value*, and each assignment has its target as its counterpart.

### Nullable Value Types

A nullable value type `<<type>>?`, also written `Nullable<<<type>>>`, where *type* is an integer type, `bool`, `char`, an enum, a tuple type or a readonly structure, is translated to `Nullable<<<type>>>`, where *type* is translated as specified in the [Types](#types) section. `Nullable` is a datatype declared in the [CAWD framework](#cawd-framework), whose names are fixed and not hashed:

```text
datatype Nullable<T> = NoValue | HasValue(Value: T)
```

A nullable type parameter, such as `T?` with the `struct` constraint, is not supported, since the `struct` constraint is not supported.

The reference types `mpq_t` and `mpz_t` of MpfrDotNet, which are value types in Dafny, are also translated to `Nullable<rational>` and `Nullable<integer>` when they can be `null` (see the [Exact Rationals](#exact-rationals) section).

The following expressions are supported. In all of them, operands are written several times, which is equivalent to evaluating them once, since their calls and creations are hoisted.

| C# | Translation result |
| -- | ------------------ |
| `null`, or the default value of `<<type>>?`, converted to `<<type>>?` | `NoValue` |
| An implicit conversion of *value* from *type* to `<<type>>?` | `HasValue(<<value>>)` |
| A cast `(<<type>>)<<x>>` | `<<x>>.Value` |
| `<<x>>.HasValue`, `<<x>> != null`, `<<x>> != default` | `<<x>>.HasValue?` |
| `<<x>> == null`, `<<x>> == default` | `<<x>>.NoValue?` |
| `<<x>>.Value` | `<<x>>.Value` |
| `<<x>>.GetValueOrDefault()` | `(if <<x>>.HasValue? then <<x>>.Value else <<default>>)` |
| `<<x>>.GetValueOrDefault(<<y>>)` | `(if <<x>>.HasValue? then <<x>>.Value else <<y>>)` |
| `<<x>> ?? <<y>>`, with *y* of type *type* | `(if <<x>>.HasValue? then <<x>>.Value else <<y>>)` |
| `<<x>> ?? <<y>>`, with *y* of type `<<type>>?` | `(if <<x>>.HasValue? then <<x>> else <<y>>)` |

Here *default* is the default value of *type* (see the [Fields](#fields) section). For `??`, if *y* contains a hoisted call or creation, or is a throw expression, the expression is hoisted as specified in the [Conditional Evaluation](#conditional-evaluation) section, with the condition `<<x>>.HasValue?`.

The operators that C# lifts to nullable value types, as given by the semantic model, are translated as follows, where *operator* is translated as for *type*:

| C# | Translation result |
| -- | ------------------ |
| A unary operator, `<<operator>><<x>>` | `(if <<x>>.HasValue? then HasValue(<<operator>><<x>>.Value) else NoValue)` |
| An arithmetic operator, `<<x>> <<operator>> <<y>>` | `(if <<x>>.HasValue? && <<y>>.HasValue? then HasValue(<<x>>.Value <<operator>> <<y>>.Value) else NoValue)` |
| A comparison, `<<x>> <<operator>> <<y>>`, with `<`, `<=`, `>` or `>=` | `(<<x>>.HasValue? && <<y>>.HasValue? && <<x>>.Value <<operator>> <<y>>.Value)` |
| `<<x>> == <<y>>` | `(<<x>>.HasValue? == <<y>>.HasValue? && (<<x>>.NoValue? \|\| <<equality>>))` |
| `<<x>> != <<y>>` | `!` followed by the translation of `==` |

Here *equality* is the translation of `<<x>>.Value == <<y>>.Value` for *type*. An operand of type *type* in a lifted operator is first converted to `<<type>>?` by C#, and therefore translated to `HasValue(<<operand>>)`. The lifted `&` and `|` on `bool?`, which have a three-valued logic, are not supported.

The default value of a nullable value type is `NoValue` (see the [Fields](#fields) section). The default value of its underlying type is a value, converted as any other: `default(int)` converted to `int?` is translated to `HasValue(0)`.

The following is informative. Dafny reports an error if it cannot prove that `<<x>>.Value` is applied to a `HasValue` value, where C# throws `InvalidOperationException`.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added by these translations have the C# operator, member name or conversion as their counterpart.

### Records

A record class, declared with `record` or `record class`, is translated as a class (see the [Class](#class) section), together with some of the members that C# generates for it, as given by the semantic model:
+ For a record with positional parameters, such as `record Person(string Name, int Age)`, each positional parameter gives an auto-property with `get` and `init` accessors, unless the record declares a property with the same name, and the primary constructor assigns them. They are translated as auto-properties and a constructor written in the source, whose body assigns each property from its parameter. A positional parameter whose property the record declares is covered below.
+ The equality operators and the `Equals(<<record>>)` method are translated to an equality function, as specified below.
+ A record gets an additional Dafny constructor, used by `with` expressions, as specified below.

The other generated members, such as `ToString()`, `GetHashCode()`, `Equals(object)`, `PrintMembers` and the copy constructor, are not translated, and calling them is not supported. `Deconstruct` is not translated either, but a deconstruction of a record is supported (see the [Deconstruction](#deconstruction) section). The interface `IEquatable<<<record>>>` that C# adds to the bases of a record is not one of its bases in the translation, unless it is written in the base list: it is left out of *bases*, and of the checks of the [Class](#class) section, since the framework doesn't declare it, and the record gets the equality function specified below instead.

A record must not derive from another record, nor be the base of another record, so that `EqualityContract` is always the type of the record. It must not be abstract, and must not declare its own copy constructor or equality operators. It can declare its own `Equals(<<record>>)` method, and its own `GetHashCode()` method, as specified in the [Record Equality](#record-equality) section.

#### Redeclared Positional Properties

A record can declare a property with the name of one of its positional parameters, such as `public string Name { get; init; } = Name ?? string.Empty;` in `record Person(string Name)`. C# then generates no property for that parameter, and the parameter is only a parameter of the primary constructor. It follows the rules of the [Primary Constructors](#primary-constructors) section: it is translated as a parameter of the constructor in the initializers of fields and properties, and captured anywhere else. A captured parameter is an instance field of the record: it is compared by the equality function, as in C#, and copied by `with` expressions (see the [Record Equality](#record-equality) and [With Expression](#with-expression) sections).

The declared property is translated as any property (see the [Properties](#properties) section), including a normalizing `init` accessor and its initializer, such as `Items.IsDefault ? [] : Items`, which the primary constructor evaluates in its first phase. The body of the primary constructor assigns only the properties that C# generates.

A deconstruction or a positional pattern on the record reads the declared property, as C# does through `Deconstruct` (see the [Deconstruction](#deconstruction) and [Patterns](#patterns) sections). The positional properties of a record are, in this specification, the properties that C# generates for its positional parameters and the properties that it declares with their names, in the order of the parameters.

The following is informative. The C#V projects redeclare the `string` and `ImmutableArray<T>` positional properties of their records, to replace a `null` or default value by an empty one, so that the invariants of the records hold. The parameter is then used only in the initializer, and is not captured.

#### Record Equality

The trait of the record gets the equality function:

```text
static predicate <<#name>>(<<#left>>: <<#trait>>?, <<#right>>: <<#trait>>?)
    reads *
{
    <<#left>> == <<#right>> || (<<#left>> != null && <<#right>> != null && <<fieldEqualities>>)
}
```

Here `<<#name>>` is the hash of the signature of the `op_Equality` operator of the record with the `m_` prefix, `<<#left>>` and `<<#right>>` are the hashes of its parameters with the `p_` prefix, and `<<#trait>>?` stands for the type of the record that can be `null`, translated as specified in the [Types](#types) section, such as `t_xxx?<g_yyy>` for a generic record. In the call below, `<<#trait>>` is the trait name with its type arguments, without `?`. *fieldEqualities* contains, for each instance field of the record, including the backing fields of its auto-properties and the fields of its captured parameters (see the [Redeclared Positional Properties](#redeclared-positional-properties) section), in the order of declaration, followed by the captured parameters, in the order of the parameters, the translation of `<<left>>.<<field>> == <<right>>.<<field>>` according to the type of the field, as specified in the [Binary Operators](#binary-operators) section, separated by ` && `. If the record has no instance field, *fieldEqualities* is `true`. If `==` is not supported for the type of a field, the record is not supported. This is the comparison that C# performs with `EqualityComparer<T>.Default`, since the classes of the compilation cannot override `Equals`.

The equality function is state-free if every instance field of the record, including the backing fields of its auto-properties, is `readonly`, and if *fieldEqualities*, or the expression of the `Equals` method described below, reads no mutable state: it compares values of integer types, `bool`, `char`, enums, strings, references, nullable value types and tuples of such values, and records and structures whose equality function is state-free, and it calls only framework functions that read no mutable state and state-free pure getters. A state-free equality function reads only `const` fields, and is declared without the `reads *` clause, so that `==` and `!=` on the record can be used in a lambda (see the [Lambda Expression](#lambda-expression) section), and in the equality function of another record.

If the record declares its own `Equals(<<record>>)` method, its expression replaces the comparison of the fields: the function is the same, with this body:

```text
    <<#left>> == <<#right>> || (<<#left>> != null && <<#right>> != null && <<equality>>)
```

The method must have an expression body, or a body that contains only a `return` statement with a value, and this expression must have the form `<<other>> is not null && <<equality>>` or `<<other>> != null && <<equality>>`, where *other* is the parameter of the method, possibly followed by more operands of `&&`. *equality* is the rest of the expression, translated as specified in the [Expressions](#expressions) section, where `this` is translated to `<<#left>>`, the parameter to `<<#right>>`, and `EqualityContract == <<other>>.EqualityContract`, or the same comparison with `this.EqualityContract`, to `true`, since a record cannot derive from another record. *equality* must satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), with `this` and the parameter allowed as parameters are, so that the function reads no mutable state other than through framework functions and state-free pure getters. Otherwise the record is not supported.

The tokens of the body translated from *equality* have their counterparts in the `Equals` method, and the tokens added around it have the name of the method as their counterpart.

A `GetHashCode()` method that the record declares is accepted and not translated, as the generated one. Calling it is not supported.

The following is informative. C# calls the `Equals(<<record>>)` method of the record for `==`, `!=` and `Equals`, so translating its expression keeps the meaning of the C# code, including a comparison of collections with `SequenceEqual` once the framework declares it as a function.

`<<left>> == <<right>>` with operands of the record type, `<<left>>.Equals(<<right>>)` with the generated `Equals(<<record>>)` method, and `!=`, are translated to a call of the equality function, preceded by `!` for `!=`:

```text
<<#trait>>.<<#name>>(<<left>>, <<right>>)
```

As a call of a framework function, this call is an expression, not hoisted, and it can be used in a condition of a contract (see the [Framework Function Call](#framework-function-call) section). The counterparts of its tokens are those of the operator, or of `Equals`.

#### With Expression

The class of the record gets an additional Dafny constructor, which assigns all the instance fields of the record from its parameters:

```text
constructor <<#withName>>(<<#parameter1>>: <<type1>>, ..., <<#parameterN>>: <<typeN>>)
    modifies (iset o: object {:nowarn} | true)
{
    <<#field1>> := <<#parameter1>>;
    ...
    <<#fieldN>> := <<#parameterN>>;
    new;
}
```

Here `<<#withName>>` is the hash of the copy constructor that C# generates for the record, such as `M:My.Namespace.Person.#ctor(My.Namespace.Person)`, with the `n_` prefix. There is one parameter for each instance field of the record, including the backing fields of its auto-properties and the fields of its captured parameters, in the order of *fieldEqualities* (see the [Record Equality](#record-equality) section). The hash of a parameter is based on the documentation comment ID of the copy constructor, followed by `/` and the name of the field, with the `p_` prefix.

```text
<<receiver>> with { <<member1>> = <<value1>>, ..., <<memberK>> = <<valueK>> }
```

Each *member* must be a field or an auto-property of the record. A `with` expression is a creation (see the [Calls and Creations](#calls-and-creations) section), whose translation result is:

```text
new <<#class>><<typeArguments>>.<<#withName>>(<<argument1>>, ..., <<argumentN>>)
```

*receiver* is first hoisted into a temporary variable, of the record type, which cannot be `null`. Each *argument* is the *value* given for the corresponding field, or for the auto-property whose backing field it is, or `<<temporary>>.<<#field>>` if none is given. The values are evaluated in the order of the C# expression, with the usual rules for hoisting.

The additional constructor has no `requires` or `ensures` clause. The preconditions of the `init` or `set` accessor of each auto-property given a value are checked before the creation (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section). As stated in the C#V Analyzer Specification, the preconditions of the primary constructor of a positional record are not checked, since C# doesn't call it.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the additional constructor have the record name as their counterpart. In a `with` expression, the tokens outside *receiver* and the values have the `with` keyword as their counterpart.

The following is informative. C# creates the copy by calling the copy constructor, then the `init` accessors of the members. The translation assigns the same values directly, which is equivalent, since the copy constructor only copies the fields, and the accessors of auto-properties only assign their backing field, after the normalization of a normalizing `init` accessor, which the translation applies to the argument (see the [Auto-Properties](#auto-properties) section).

#### With Expression on an External Record

The fields of an external record are not declared (see the [External Types](#external-types) section), so a `with` expression on a record class that is an external type is translated as C# executes it: a call of the clone method of the record, which C# generates with the name `<Clone>$`, followed by a call of the `init` or `set` accessor of each member on the copy, in the order of the source:

```text
var <<copy>>: <<type>> := <<receiver>>.<<#clone>>();
<<copy>>.<<#accessor1>>(<<value1>>);
...
<<copy>>.<<#accessorK>>(<<valueK>>);
```

*receiver* is first hoisted into a temporary variable of the record type, which cannot be `null`, as for a record with source. `<<#clone>>` is the hash of the signature of the clone method, `{Clone}$` in its documentation comment ID, with the `m_` prefix, and the declaration of the external type declares it as one of its methods, although C# code cannot refer to it by name. *copy* is a temporary variable, which replaces the `with` expression. Each *member* must be a property whose accessor is declared, and each call is translated as the assignment of a property (see the [Expression Statement](#expression-statement) section), with an `Outcome` if the accessor can throw. Each *value* is evaluated before the call of its accessor, with the usual rules for hoisting. The clone method must be declared, and return the record type: a `with` expression on an external record whose clone method returns a base record is not supported (`UnsupportedExpression`), and neither is a `with` expression on an external structure.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens outside *receiver* and the values have the `with` keyword as their counterpart, except the name of each accessor and its parentheses, which have the assignment of the member as their counterpart.

The following is informative. The declarations of an external type have no contracts, so Dafny knows nothing of the properties of the copy, as for any value of an external type.

### Readonly Structures

A readonly structure, declared with `readonly struct` or `readonly record struct`, is translated to a Dafny datatype. Mutable structures, declared with `struct` or `record struct` without `readonly`, are not supported: their translation would require rewriting every modification of a copy. The same applies to the values of a structure declared in the framework that is not readonly in .NET, such as `System.HashCode`, while its static methods can be called (see the [Static Methods](#static-methods) section).

A union type of C# 15, declared with `union`, such as `public union Pet(Cat, Dog);`, is not supported (`UnionType`), whether it is in the compilation or in a referenced assembly. It is reported when it is listed, when it is the type of a member, a parameter, a local variable or an expression of a translated symbol, at the location of that symbol or expression, and at a union conversion, such as `Pet p = cat;`, which creates a union value from a value of one of its case types.

```text
<<modifiers>> readonly struct <<name>><<typeParameters>> : <<bases>> <<constraints>> { <<members>> }
```

*modifiers*: access modifiers and `partial` are ignored, others are unsupported. A partial structure is translated as a partial class (see the [Partial Classes and Interfaces](#partial-classes-and-interfaces) section).

*typeParameters* and *constraints*: as for a class, except that constraints are not supported, other than `notnull`.

*bases* must be empty: a structure that implements an interface is not supported, since a Dafny datatype cannot extend a trait whose values are references. The interface `IEquatable<<<structure>>>` that C# adds to a readonly record structure is not one of its bases, unless it is written in the base list, as for a record (see the [Records](#records) section).

*members* can contain methods, fields, constructors, properties and static members. A structure is translated into its own `DafnyFile`, whose name is based on the hash of the structure with the `x_` prefix. Translation result:

```text
datatype <<#name>><<typeParameters>> = <<#constructorName>>(<<fields>>)
{
    <<members>>
}
```

Here `<<#name>>` is the hash of the structure with the `x_` prefix, and `<<#constructorName>>` is the same hash with the `y_` prefix. A structure type is translated to `<<#name>>`, followed by its type arguments if it is generic.

*fields*: for each instance field of the structure, including the backing fields of its auto-properties, in the order of declaration, `<<#field>>: <<type>>`, separated by `, `, where `<<#field>>` is the hash of the field with the `f_` prefix. A field access `<<value>>.<<field>>` is translated to `<<value>>.<<#field>>`, and `this.<<field>>` or `<<field>>` in a member to `this.<<#field>>`. Fields of a readonly structure cannot be assigned, except in its constructors.

*members*:
+ An instance method is translated as specified in the [Method](#method) section, in the datatype, where `this` is the value of the structure. It cannot be `virtual` or `abstract`. It is called as a method of a class, with a receiver of the structure type.
+ A property is translated as specified in the [Properties](#properties) section. An auto-property has `get` and `init` accessors, or only a `get` accessor: its `get` accessor is a pure getter that returns its backing field.
+ Static members are translated as specified in the [Static Members](#static-members) section, with the hash of the structure in place of the hash of the class: static methods and functions are in the datatype, and are called with `<<#name>>` in place of the trait name.
+ Constructors are translated as specified below.

#### Structure Constructors

Each constructor of the structure is translated to a static method of the datatype:

```text
static method <<#name>>(<<parameters>>) returns (result: <<#structure>><<typeArguments>>)
    modifies (iset o: object {:nowarn} | true)
{
    var <<#field1>>: <<type1>> := <<initial1>>;
    ...
    var <<#fieldN>>: <<typeN>> := <<initialN>>;
    <<body>>
    result := <<#constructorName>>(<<#field1>>, ..., <<#fieldN>>);
}
```

Here `<<#name>>` is the hash of the constructor with the `n_` prefix. For each instance field, in the order of declaration, *initial* is its initializer, or its default value (see the [Fields](#fields) section). A field with neither is declared without a value, `var <<#field>>: <<type>>;`, and Dafny reports an error if the body doesn't assign it on all paths.

*body* is the body of the constructor, translated as the body of a method, except that an assignment of a field or of an auto-property of `this`, and a read of such a field, use the local variable of the field. Any other use of `this`, such as `this.Validate()` or passing `this` as an argument, is translated to the value `<<#constructorName>>(<<#field1>>, ..., <<#fieldN>>)`, built from the current values of the local variables of the fields: C# requires all the fields to be assigned before `this` is used in this way, and the methods of a readonly structure cannot modify it, so the value is the same. A `return;` statement is translated to `result := <<#constructorName>>(<<#field1>>, ..., <<#fieldN>>); return;`. A constructor initializer `this(<<arguments>>)` calls another constructor of the structure first: the declarations of the local variables of the fields are then replaced by `var <<temporary>>: <<#structure>><<typeArguments>> := <<#structure>><<typeArguments>>.<<#otherName>>(<<arguments>>);`, followed by `var <<#field>>: <<type>> := <<temporary>>.<<#field>>;` for each field, where `<<#otherName>>` is the name of the called constructor. As in C#, the field initializers are then not evaluated. `this()` without a declared parameterless constructor uses the default value of the structure instead of a call. For a readonly record structure with positional parameters, the primary constructor assigns each positional property from its parameter.

A structure constructor cannot throw, as a class constructor: an exception that would leave it is translated to `assert false;` (see the [Exception Exits](#exception-exits) section). Its contracts give the clauses of the static method (see the [Contracts of Constructors](#contracts-of-constructors) section). An assignment of an auto-property in *body* assigns the local variable of its backing field, and the preconditions of its `set` or `init` accessor are checked before it (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section).

A creation `new <<structure>>(<<arguments>>)` is a call of this method: `<<#structure>><<typeArguments>>.<<#name>>(<<arguments>>)`, translated in place in a direct position and hoisted elsewhere, as a call (see the [Calls and Creations](#calls-and-creations) section). `new <<structure>>()` without a declared parameterless constructor, and the default value of the structure, are translated to `<<#constructorName>>(<<default1>>, ..., <<defaultN>>)`, with the default values of the fields. If a field has no default value, the structure has no default value, and these expressions are not supported. A readonly structure without source has a default value if the framework manifest marks it with `HasDefault`, such as `System.Threading.CancellationToken` or `System.Collections.Immutable.ImmutableArray<T>`, and if it is an external readonly structure, which is declared as a datatype without fields (see the [External Types](#external-types) section): its default value is `<<#structure>><<typeArguments>>.<<#constructorName>>`, the constructor of its datatype without fields. Another structure without source has no default value.

#### Structure With Expression

`<<value>> with { <<member1>> = <<value1>>, ..., <<memberK>> = <<valueK>> }`, with *value* of a structure type, is translated to the datatype update:

```text
<<value>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>)
```

Each *member* must be a field or an auto-property, whose backing field is then used. The expression is not a creation, and is translated in place, unless the accessor of a member has preconditions, which are checked before the expression (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section).

#### Structure Equality

`==`, `!=` and `Equals(<<structure>>)` are supported for a readonly record structure only, with an equality function, as for a record (see the [Record Equality](#record-equality) section), declared in the datatype:

```text
static predicate <<#name>>(<<#left>>: <<#structure>><<typeArguments>>, <<#right>>: <<#structure>><<typeArguments>>)
    reads *
{
    <<fieldEqualities>>
}
```

Structure values cannot be `null`, so the function only compares the fields. As for a record, the function is state-free, and declared without the `reads *` clause, if its comparisons read no mutable state. For a structure that is not a record, these operators are not defined unless the structure declares them, and user-defined operators are not supported.

The following is informative:
+ A conversion of a structure to `object` or to an interface, which copies it into a heap object, is not supported, since a structure cannot implement an interface. The exception is specified in the [Collection Structure Conversions](#collection-structure-conversions) section.
+ A datatype value is not stored in the heap. A local variable of a structure type therefore keeps all that Dafny knows about it across calls, unlike an object, whose fields a call can modify (see the [Frame](#frame) section). A field of a structure type in an object follows the rule of the other fields.
+ The framework can declare structures, such as `KeyValuePair<TKey, TValue>`, as datatypes that follow these rules.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the datatype declaration outside entities have the structure name as their counterpart. In a constructor, the declarations of the local variables of the fields have the field names as their counterpart, and the final assignment of `result` has the constructor name. In a datatype update, the added tokens have the `with` keyword as their counterpart.

### Collection Structure Conversions

The conversion of a readonly structure to an interface is supported only when it is an implicit conversion, as given by the semantic model, where:
+ The structure is `System.Collections.Immutable.ImmutableArray<T>`.
+ The destination type is `System.Collections.Generic.IReadOnlyList<T>` or `System.Collections.Generic.IReadOnlyCollection<T>`, with the same type argument, including its nullable annotations, at any depth. The destination type itself can be one that can be `null`.

The conversion can be used wherever an implicit conversion is, such as for an argument, for the receiver of an extension member, in an assignment or in a `return` statement. The framework declares in the datatype of the structure a static method with the fixed name `ToReadOnlyList`, and the conversion is translated as a call of this method:

```text
<<#structure>><<typeArguments>>.ToReadOnlyList(<<value>>)
```

The call is hoisted, as any method call (see the [Call Hoisting](#call-hoisting) section). In C#, the conversion creates an object, so the conversion follows the rules of a creation: it is not supported where calls cannot be hoisted, such as in a condition of a contract, a method whose expression has this conversion is not pure-eligible (see the [Pure Methods](#pure-methods) section), and a lambda that has it doesn't satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section).

`ToReadOnlyList` has the precondition that *value* is not the default value of the structure, and the postcondition that `Elements()` of its result is `Elements()` of *value*. The tokens added have *value* as their counterpart.

The following is informative:
+ In C#, the conversion of a default `ImmutableArray<T>` succeeds, and the use of its result throws `InvalidOperationException`. The translation is stricter: Dafny reports the conversion itself, unless it can prove that the value is not the default one, as for the other uses of an `ImmutableArray<T>`.
+ `ToReadOnlyList` doesn't state that its result is a new object. Two conversions of the same array give two objects, which `==` finds different, but which `Equals` finds equal, and the equality of records compares a property of an interface type with `Equals`, while its translation compares references. Dafny therefore knows neither that the results of two conversions are the same object nor that they are different ones, and can prove nothing that is false in C#.
+ A type declared with an interface type has mutable elements as far as Dafny knows. After a call, which can modify any object (see the [Frame](#frame) section), Dafny forgets the elements of the result of a conversion that was stored in a local variable, but not those of the array. Each use of the array itself as an argument is a new conversion, with known elements.
+ C# prefers a parameter of type `IReadOnlyCollection<T>` to one of type `IEnumerable<T>` for an `ImmutableArray<T>`. When a method has both versions, a call with an array uses this conversion, and a call with a LINQ chain gives a sequence (see the [Sequence Parameters](#sequence-parameters) section).
+ Arrays have no such conversion (see the [Array Conversions](#array-conversions) section): an array can be copied first to an `ImmutableArray<T>`.

### Type Parameters

```text
<<variance>> <<name>>
```

*variance*: `in` and `out` are ignored. A conversion that relies on variance is not supported anyway, since it is neither an identity conversion nor a conversion to a base (see the [Expressions](#expressions) section). Dafny only supports invariant type parameters for traits.

Translation result:

```text
<<#name>><<characteristics>><<bounds>>
```

Here `<<#name>>` is the hash of the type parameter, with the `g_` prefix. *characteristics* is `(==)` if the type parameter has the `class` constraint, and empty otherwise.

The *typeParameters* entity of a class, an interface or a method is empty if there are no type parameters. Otherwise, it is translated to `<`, followed by the translation of each type parameter, separated by `, `, and by `>`.

*bounds* is obtained from the constraints of the type parameter, written in a `where` clause of the *constraints* entity of the class, the interface or the method. Each constraint is translated as follows, and the translations are concatenated: The type parameters of the types and methods declared in the framework have no bounds: the framework declares them without their constraints, as specified in the Type Declarations and Method Declarations sections of the [CAWD Framework specification](CAWD-Framework-Specifications.md). Their constraints are not checked against the rules of this section.

| C# constraint | Translation |
| ------------- | ----------- |
| `class` | Empty, and *characteristics* is `(==)` |
| `notnull` | Empty |
| A class or an interface type | ` extends ` followed by the type, translated as specified in the [Types](#types) section, without a `?` |

Other constraints are not supported. This excludes, among others, `class?`, `struct`, `unmanaged`, `new()`, `default`, a type parameter, and a class or interface type with the `?` annotation.

A class or interface used as a constraint must have no bases, directly or in the CAWD framework: an interface with no base interface, or a class with no base class and no interface. This avoids an internal error of Dafny 4.11, which fails to verify code that uses a value of a type parameter whose bound is a trait with a parent other than `object`. This restriction can be lifted when Dafny is fixed.

Dafny requires the `--type-system-refresh` option for bounds to be used (see the [CAWD Framework](#cawd-framework) section). With it, a value of a type parameter can be converted to one of its bounds, but its members cannot be accessed directly: a call on such a value goes through an explicit conversion (see the [Call](#call) section).

`notnull` is ignored because a type parameter type cannot be `null` in Dafny (see the [Types](#types) section). `class` gives the equality characteristic `(==)`, so that values of the type parameter can be compared by reference (see the [Binary Operators](#binary-operators) section). Dafny reference types support equality, and arrow types don't, which rejects a `Func` type argument (see the [Function Types](#function-types) section).

The following is informative. The bound ` extends object`, which would state that the type parameter is a reference type, is not used: Dafny 4.11 rejects `object` and `object?` as bounds of a type parameter, with the error `type parameter passed to type must meet type bound 'object'`, even in the declaration of the type parameter.

Counterparts (see the [Token Mapping](#token-mapping) section): in *bounds*, `extends` and the translated type have the C# constraint as their counterpart. In *typeParameters* and *typeArguments*, `<`, `>` and `,` have the corresponding C# tokens as their counterparts if they exist, and the class, interface or method name otherwise.

#### Nullable Type Parameters

Dafny has no nullable form of a type parameter: `?` applies to the types of classes, traits and arrays. A type parameter with the `?` annotation, `T?`, is therefore not supported (`NullableTypeParameter`), except in the declaration of a method, including an accessor, whose root method has a declaration generated from metadata (see the [Identifiers](#identifiers) section): a method of an external type (see the [External Types](#external-types) section), or a method of a type that the framework declares without a Dafny model, which the framework builder generates. Such declarations have no body. A method of a type declared in a Dafny model is declared as the model writes it, which represents `T?` its own way, for example as `T`, and has no nullable forms. Each type parameter `T` that the signature of the root method uses with the `?` annotation, in the type of a parameter, including a `ref` or `out` parameter, or in the return type, at any depth, such as in `List<T?>`, gets a type parameter of the method, the nullable form of `T`, whether `T` is a type parameter of the method or of its containing type, or of a type that contains it. A type parameter of a type has a nullable form only if the root method cannot be overridden or implemented: neither abstract nor virtual, nor a member of an interface. In the others, such as `IComparer<T>.Compare(T?, T?)`, a `T?` of a type parameter of the type stays not supported, and the framework builder excludes them, since a method with source that overrides or implements them would need the nullable form in its body:
+ Its name is a hash with the `g_` prefix. For a type parameter `T` of the method, identified by `<<signature>>/T` (see the [Identifiers](#identifiers) section), it is the hash of `<<signature>>/T?`. For a type parameter `T` of a type, identified by `<<typeId>>/T`, it is the hash of `<<signature>>/<<typeId>>/T?`, where *signature* is the signature of the root method: each method has its own nullable forms of the type parameters of its type.
+ The nullable forms are added after the type parameters of the method: first those of the type parameters of the method, in their order, then those of the type parameters of the types, from the outermost containing type to the type of the root method, and in their order. They have no bounds, as the type parameters of a method whose root method has no source. A method that has no type parameter but has nullable forms gets a list of type parameters with them only.
+ Each use of `T?` in the signature is translated to the name of the nullable form, and each use of `T` without annotation to the name of `T`. A method that overrides or implements its root method declares the same nullable forms, and so does the redeclaration of an inherited method in the class of a type (see the [External Types](#external-types) section). When the root method has nullable forms of type parameters of its type, the types of the signature are those of the declaration of the root method, as written in its type, where each `T` without annotation is translated to its type argument in the type of the method, and each `T?` to its nullable form, so that the nullable form remains a type parameter when the type argument of `T` is not one, as in `class StringBox : Box<string>`.

A call of such a method, including the call of an accessor for the read or the assignment of a property, gives, after the type arguments of the method, the type argument of each nullable form, in the same order: the type argument of `T`, translated with the `?` annotation if it is a class, an interface or an array, such as `t_xxx?` for `string`, and translated as it is otherwise, such as `int32` for `int`, since C# gives `T?` the type `T` when `T` is a value type. For a type parameter of the method, the type argument is that of the call. For a type parameter of a type, it is the type argument of that type as constructed from the type of the receiver, through its containing types and its bases: for `box.Get()` with a receiver of type `Box<string>`, whose `Get` returns `T?` for the type parameter `T` of `Box<T>`, the call is `box.Get<t_xxx?>()`. A type argument that is itself a type parameter has no nullable form, and the call is not supported (`NullableTypeParameter`).

The following is informative:
+ Dafny generics are invariant: the nullable form of `T` cannot be `T` instantiated with a nullable type argument, since `T` can appear elsewhere in the signature without annotation, as in `JsonSerializer.Deserialize<TValue>(string, JsonTypeInfo<TValue>)`, which returns `TValue?`. With its own type parameter, the call `Deserialize<string>(json, info)` is translated with the type arguments `<t_xxx, t_xxx?>`, and `JsonTypeInfo<string>` matches the parameter type.
+ The nullable form of a type parameter of a type is a type parameter of the method rather than of the type, so that the type keeps its type parameters, and its other uses are unchanged. The declaration has no body: Dafny doesn't need a relation between `T` and its nullable form, which the caller gives.
+ A `T?` in translated code, whose body must be verified with values of the nullable form, is not supported, and neither is a method with source whose root method has nullable forms.

### Parameters

```text
<<modifiers>> <<type>> <<name>> = <<default>>
```

*modifiers* must be empty, except for `this` on the first parameter of an extension method, which is ignored (see the [Extension Methods](#extension-methods) section), and for `ref`, `out`, `in` and `ref readonly`, which are translated as specified in the [Reference Parameters](#reference-parameters) section. A `params` parameter is supported if its type is a single-dimensional array or `ReadOnlySpan<T>`, and is then translated as a parameter of that type (see the [Arrays](#arrays) and [Spans](#spans) sections). This excludes `params` parameters of other collection types, and `scoped`, except on a parameter of a span type, where it is ignored. A constructor cannot have `out` or `ref` parameters, since a Dafny constructor has no return values: `in` and `ref readonly` are its only supported modifiers.

*default* is ignored: the values of omitted optional arguments are added at the calls that omit them (see the [Call](#call) section).

Translation result:

```text
<<#name>>: <<type>>
```

Here `<<#name>>` is the hash of the parameter, with the `p_` prefix, and *type* is translated as specified in the [Types](#types) section.

Counterparts (see the [Token Mapping](#token-mapping) section): `:` has the parameter name as its counterpart.

Dafny parameters cannot be assigned. For this reason, a statement that assigns a parameter is not supported (see the [Statements](#statements) section), unless it is a `ref` or `out` parameter.

### Reference Parameters

C# passes a `ref`, `out` or `in` argument by reference: the method reads and writes the variable of the caller. Dafny has no references to variables. The translation copies the value of a `ref` argument into the method, and the values of `ref` and `out` parameters back to the caller when the method returns. This is equivalent to passing by reference under the rules on arguments given below.

#### Out and Ref Parameters

An `out` parameter is translated to an additional return value of the method, and is not a Dafny parameter. A `ref` parameter is translated to both: a parameter, which receives the value of the argument, and an additional return value, which gives the value of the variable at the end of the method.

For a method that cannot throw (see the [Throwing Methods](#throwing-methods) section), the additional return values follow `result`, or replace it for a method that returns `void`, in the order of the parameters:

```text
method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>, <<#name1>>: <<type1>>, ..., <<#nameN>>: <<typeN>>)
```

Here each `<<#name>>` is the hash of an `out` or `ref` parameter, with the `p_` prefix, and *type* its type. In *parameters*, a `ref` parameter is translated as `<<#incoming>>: <<type>>`, where `<<#incoming>>` is the same hash with the `o_` prefix, and an `out` parameter is left out. The body of the method begins with `<<#name>> := <<#incoming>>;` for each `ref` parameter. In the body, the parameter is then the return value `<<#name>>`, which can be assigned, as a local variable.

For a method that can throw, the values of `out` and `ref` parameters are part of the normal result: the return type is `Outcome<(<<returnType>>, <<type1>>, ..., <<typeN>>)>`, with `()` as *returnType* for a method that returns `void` (see the [Outcome Type](#outcome-type) section). In the body, each `out` or `ref` parameter is a local variable, declared at the beginning of the body: `var <<#name>>: <<type>>;` for an `out` parameter, and `var <<#name>>: <<type>> := <<#incoming>>;` for a `ref` parameter. A normal return assigns `result := Normal((<<value>>, <<#name1>>, ..., <<#nameN>>));`, with `()` as *value* for a method that returns `void`, and the statement `result := Normal(());` at the beginning of the body of a `void` method is not written. Instead, in a `void` method, `return;` is preceded by this assignment, and the body ends with it, for the paths that reach the end of the body. An exception carries no value for the parameters.

The following is informative. C# requires an `out` parameter to be assigned before each normal return. Dafny checks the same for a variable of a type that has no default value. On an exceptional path, no value is needed, which is why the values are in the `Outcome` rather than in separate return values.

In the conditions of contracts (see the [Conditions](#conditions) section), a `ref` parameter is translated to `<<#incoming>>` in a precondition, its value when the method is called, and to `<<#name>>` in a postcondition, its value when the method returns, or to `result.value.<<i>>` for a method that can throw, where *i* is the position of the parameter in the tuple. An `out` parameter cannot be used in a precondition, and is translated in the same way in a postcondition. In the operand of a C#V old value, a `ref` parameter is translated to `<<#incoming>>` (see the [C#V Extensions](#cv-extensions) section).

A dispatcher method passes the incoming values to the implementation method and returns its return values (see the [Virtual and Overriding Methods](#virtual-and-overriding-methods) section). Documentation comment IDs distinguish `ref` and `out` parameters from others with `@`, such as `M(System.Int32@)`, so signatures and hashes need no change.

#### Calls With Out and Ref Arguments

An argument for an `out` parameter is `out <<target>>`, and an argument for a `ref` parameter is `ref <<target>>`. *target* must be one of the following:
+ A local variable, or a `ref` or `out` parameter of the calling method, which is a variable in the translation.
+ For an `out` argument, a declaration `out <<type>> <<name>>` or `out var <<name>>`, which declares a local variable, or a discard `out _`.

The targets of a call must be distinct variables. A field, a property, an array element or a parameter that is neither `ref` nor `out` is not supported as a target. In addition, in the `try` block of a `try` statement, a target of a call of a method that can throw must be a variable declared in that `try` block.

The following is informative. With these rules, the called method cannot reach the variable of a target other than through its parameter: a lambda or a local function only captures variables that are never assigned, and C# doesn't allow capturing `ref` and `out` parameters. Copying the values in and out therefore gives the same results as passing by reference. The only difference is on an exceptional path: by reference, the method can have assigned the variable before throwing, while the copy doesn't assign it. The rule on `try` blocks makes this difference unobservable, since the variable is out of scope in the `catch` and `finally` blocks and after the `try` statement.

A call with `out` or `ref` arguments is always hoisted, even in a direct position (see the [Calls and Creations](#calls-and-creations) section). For a method that cannot throw, it gives the statements:

```text
var <<temporary0>>: <<returnType>>, <<temporary1>>: <<type1>>, ..., <<temporaryN>>: <<typeN>> := <<call>>;
<<assignment1>>
...
<<assignmentN>>
```

The declaration of `<<temporary0>>` is not written for a method that returns `void`. In *call*, the arguments of `ref` parameters are the targets, translated as variables, in their positions, and the arguments of `out` parameters are left out. Each *assignment* gives the value of a temporary to its target: `<<#target>> := <<temporary>>;` for an existing variable, `<<#target>> := <<temporary>>;` for a declaration, whose variable is declared before the statement that contains the call, without a value, as a pattern variable (see the [Is Pattern Expression](#is-pattern-expression) section), so that it stays in scope when the call is hoisted under a condition (see the [Conditional Evaluation](#conditional-evaluation) section), and nothing for a discard. The call is then replaced by `<<temporary0>>`.

For a method that can throw, the call gives the statements specified in the [Calls of Throwing Methods](#calls-of-throwing-methods) section, followed by the assignments, where the value of the *i*-th target is `<<temporary>>.value.<<i>>`. The call is then replaced by `<<temporary>>.value.0`.

Counterparts (see the [Token Mapping](#token-mapping) section): each assignment has its target as its counterpart, and the declarations of the temporaries have the call as their counterpart.

#### In Parameters

An `in` or `ref readonly` parameter is translated as a parameter without modifier: the method cannot modify it, so passing a copy of its value is equivalent to passing a reference, unless the variable of the argument is modified during the call through another path. For this reason, the argument must be one of the following:
+ A local variable, a parameter, or a `readonly` field, which is a `const` field in the translation (see the [Fields](#fields) section).
+ An expression that is not a variable, for which C# passes a reference to a temporary copy.

A field that is not `readonly` or an array element is not supported as the argument of an `in` or `ref readonly` parameter. The `in` or `ref` modifier of the argument, if written, is ignored.

### Statements

The statements described in this section are supported. Other statements are not.

When the statement that follows `if`, `else`, `while` or `for` is not a block, it is translated as if it were a block that contains only that statement, because Dafny requires braces in these places.

Some statements contain a *value*, which is an expression, translated as specified in the [Expressions](#expressions) section. When a value is a call or a creation, it is translated as specified in the [Calls and Creations](#calls-and-creations) section. Calls and creations elsewhere in a statement are hoisted, as specified in the [Call Hoisting](#call-hoisting) section.

#### Block

```text
{ <<statements>> }
```

Translation result:

```text
{
    <<statements>>
}
```

*statements*: each statement is translated in order.

#### Empty Statement

```text
;
```

The translation result is empty.

#### Local Variable Declaration

```text
<<modifiers>> <<type>> <<declarators>>;
```

*modifiers* must be empty, except `using`, which makes the declaration a using declaration (see the [Using Statement](#using-statement) section), and `const`. This excludes `await using` and `ref` declarations.

A declaration with the `const` modifier gives no Dafny statement: each use of a local constant has a constant value, and is translated as specified in the [Constants](#constants) section. The type of the constant must be supported.

*type* is ignored. The type of each variable is obtained from the semantic model, so that `var` is supported, and translated as specified in the [Types](#types) section.

*declarators*: each declarator, of the form `<<name>> = <<value>>` or `<<name>>`, gives one Dafny statement:

```text
var <<#name>>: <<type>> := <<value>>;
```

```text
var <<#name>>: <<type>>;
```

Here `<<#name>>` is the hash of the variable, with the `v_` prefix, and *value* is translated as specified at the beginning of the [Statements](#statements) section.

Counterparts (see the [Token Mapping](#token-mapping) section): `var` and `:` have the C# *type* as their counterpart, `:=` has the `=` of the declarator, and `;` has the `;` of the declaration.

#### Expression Statement

An expression statement must have one of the forms of the following table, where *target* must be a local variable, a field access, a property access, an array element access or an element access of a framework collection, and *value* is an expression. In the first form, a *value* that is itself a call or a creation is translated in place, unless *target* is in the guarded state of a class with mutable invariants (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section). Otherwise, calls and creations in *value* are hoisted (see the [Call Hoisting](#call-hoisting) section).

| C# form | Translation result |
| ------- | ------------------ |
| `<<target>> = <<value>>;` | `<<target>> := <<value>>;` |
| `<<target>> += <<value>>;` | `<<target>> := <<target>> + (<<value>>);` |
| `<<target>> -= <<value>>;` | `<<target>> := <<target>> - (<<value>>);` |
| `<<target>> *= <<value>>;` | `<<target>> := <<target>> * (<<value>>);` |
| `<<target>> /= <<value>>;` | `<<target>> := <<target>> / (<<value>>);` |
| `<<target>> %= <<value>>;` | `<<target>> := <<target>> % (<<value>>);` |
| `<<target>>++;` or `++<<target>>;` | `<<target>> := <<target>> + 1;` |
| `<<target>>--;` or `--<<target>>;` | `<<target>> := <<target>> - 1;` |
| `<<call>>;` for a method that returns `void` | `<<call>>;` |
| `<<call>>;` for a method that returns a value, or `<<creation>>;` | `var _ := <<call>>;` or `var _ := <<creation>>;` |
| `_ = <<value>>;`, where `_` is a discard | `var _ := <<value>>;` |

*target*:
+ A local variable is translated to the hash of the variable, with the `v_` prefix.
+ A field access, of the form `<<receiver>>.<<name>>` or `<<name>>`, is translated as specified in the [Field Access](#field-access) section. *receiver* must not be of a type parameter type, since Dafny cannot assign a field through a conversion. If *receiver* is not `this`, a parameter or a local variable, it is hoisted into a temporary variable before the statement (see the [Call Hoisting](#call-hoisting) section), so that it is evaluated once and first, as in C#, even when the translation result repeats *target*. A `readonly` field cannot be a target, except in the phase one assignments of a constructor (see the [Constructors](#constructors) section).
+ A property access, of the form `<<receiver>>.<<name>>` or `<<name>>`, is translated as for a field access, with the same rule for *receiver*, and with these differences: each occurrence of *target* that is read in the translation result, such as the right one in `<<target>> := <<target>> + 1;`, is a call of the `get` accessor (see the [Property Access](#property-access) section), which is hoisted; and the assignment `<<target>> := <<expression>>;` of the translation result becomes a call of the `set` accessor, `<<receiver>>.<<#setName>>(<<expression>>);`, or `<<#setName>>(<<expression>>);` without a receiver, where `<<#setName>>` is the name of the method of the `set` accessor. For example, `o.Count += 2;` is translated to `var h_1: int32 := p_o.m_xxx(); p_o.m_yyy(h_1 + (2));`, where `m_xxx` and `m_yyy` stand for the names of the accessor methods. In a constructor, an assignment of a `get`-only auto-property, or an assignment of an auto-property that is a phase one assignment, assigns the backing field instead (see the [Auto-Properties](#auto-properties) section). An assignment of an auto-property of the guarded state of a class with mutable invariants also does, in any member (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section).
+ An array element access, of the form `<<array>>[<<index>>]`, is translated as specified in the [Array Element Access](#array-element-access) section. If *array* or *index* is not a parameter, a local variable or a constant, it is hoisted into a temporary variable before the statement, so that both are evaluated once and first, as in C#, *array* before *index*.
+ An element access of a class or a structure declared in the framework, of the form `<<collection>>[<<index>>]`, is a call of the `set` accessor of its indexer, which must be declared in the framework, such as the `set_Item` accessor of `Dictionary<TKey, TValue>`. It is translated as a property access, with *collection* and *index* hoisted as *array* and *index* are for an array element access: the assignment `<<target>> := <<expression>>;` of the translation result becomes `<<collection>>.<<#setName>>(<<index>>, <<expression>>);`, where `<<#setName>>` is the name of the `set` accessor, and each occurrence of *target* that is read is an element access, which must be supported (see the [Element Access](#element-access) section). The call follows the rules of calls, including those of the [Calls of Throwing Methods](#calls-of-throwing-methods) section.
+ A target that is a parameter, or anything else, is not supported. A discard `_`, as given by the semantic model, is supported only in the form `_ = <<value>>;`, which evaluates *value* for its effects, such as the throw expression of `_ = x ?? throw new ArgumentNullException(nameof(x));` (see the [Null-Coalescing Operator](#null-coalescing-operator) section). A variable named `_` is a local variable, not a discard. Dafny allows several `var _` declarations in the same scope.

An expression statement that calls `System.Diagnostics.Debug.Assert` is translated as specified in the [Assertions](#assertions) section, an invariant call as specified in the [Loop Invariants](#loop-invariants) section, an expression statement that calls a throw helper of an argument exception, as specified in the [Argument Guards](#argument-guards) section, and an expression statement that is a null-conditional call, as specified in the [Null-Conditional Operators](#null-conditional-operators) section.

When *target* has the type `string`, the `+` of the `+=` translation result is translated as the `+` operator on strings (see the [Binary Operators](#binary-operators) section): `<<target>> := <<#string>>.<<#name>>(<<target>>, <<value>>);`. The parentheses around *value* are then not written.

The operator of a compound assignment is the binary operator that C# applies, as given by the semantic model, and must be supported as specified in the [Binary Operators](#binary-operators) section, with its operand types. For example, `/=` is supported only if the operator applies to an unsigned integer type. C# can convert *target* before the operation, and convert the result back to the type of *target*: for example, with a `byte` *target*, `b += 1` computes `(byte)(b + 1)` in `int`. These conversions, given by the semantic model (`ICompoundAssignmentOperation.InConversion` and `OutConversion`), are translated as an implicit conversion and as a cast, respectively (see the [Expressions](#expressions) and [Cast Expression](#cast-expression) sections). For example, `b += i`, with a `byte` `b` and an `int` `i`, is translated to `v_b := (((v_b as int32) + (v_i)) as uint8);`. Dafny then reports a result out of range, as for an overflow (see the [Types](#types) section). Increments and decrements need no conversion, since C# defines them on every integer type and on `char`.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ Each occurrence of *target* has the C# *target* as its counterpart. For a property, the call of the `set` accessor, including its parentheses, has the C# operator as its counterpart.
+ `:=`, the operator added by a compound assignment, an increment or a decrement, the parentheses around *value* and the `1` have the C# operator (`=`, `+=`, `++` and so on) as their counterpart.
+ `var`, `_` and `:=` added before a call or a creation have the C# call or creation as their counterpart.

#### Assertions

```text
System.Diagnostics.Debug.Assert(<<condition>>, <<arguments>>);
```

An expression statement that is a call of one of the `Assert` methods of `System.Diagnostics.Debug`, as given by the semantic model, is translated to:

```text
assert <<condition>>;
```

*condition* is the first argument, an expression of type `bool`, translated as specified in the [Expressions](#expressions) section. Nothing can be hoisted from it: it must contain no call, no creation and no pattern variable, except calls of framework functions and reads of pure getters, which are expressions, and no throw expression. *arguments*, the message and the other arguments that the overload takes, if any, are ignored and not evaluated. `System.Diagnostics.Debug` doesn't need to be declared in the framework, and the rule on symbols with no source doesn't apply to these calls.

The following is informative:
+ The `Assert` methods have the `Conditional("DEBUG")` attribute: C# removes their calls, including the evaluation of their arguments, unless the `DEBUG` symbol is defined. The translation verifies the condition whatever the configuration, as a proof obligation: Dafny reports an error if it cannot prove that the condition holds, and then assumes it. Ignoring the other arguments gives the behavior of a build without `DEBUG`.
+ `Debug.Assert(false)` states that a point cannot be reached, as `assert false;` does in the translation of a `throw` statement (see the [Throw Statement](#throw-statement) section).

Counterparts (see the [Token Mapping](#token-mapping) section): `assert` and `;` have the call as their counterpart, and the translated *condition* follows the usual rules.

#### Argument Guards

The static throw helpers of the argument exceptions check a condition on an argument, and throw an exception that derives from `System.ArgumentException` if it doesn't hold. A `throw` statement of such an exception is translated to `assert false;` (see the [Throw Statement](#throw-statement) section), so these helpers are translated in the same way, as the assertion of the condition that they check. An expression statement that is a call of one of the following methods, as given by the semantic model, is translated to `assert <<condition>>;`, where *condition* is the translation of the C# expression of the table, with *x* and *y* the translated arguments:

| Method | Asserted C# condition |
| ------ | --------------------- |
| `ArgumentNullException.ThrowIfNull(x)` | `x != null`, or `x.HasValue` for a nullable value type |
| `ArgumentException.ThrowIfNullOrEmpty(x)` | `x != null && x.Length > 0` |
| `ArgumentException.ThrowIfNullOrWhiteSpace(x)` | `!string.IsNullOrWhiteSpace(x)` |
| `ArgumentOutOfRangeException.ThrowIfZero(x)` | `x != 0` |
| `ArgumentOutOfRangeException.ThrowIfNegative(x)` | `x >= 0` |
| `ArgumentOutOfRangeException.ThrowIfNegativeOrZero(x)` | `x > 0` |
| `ArgumentOutOfRangeException.ThrowIfEqual(x, y)` | `x != y` |
| `ArgumentOutOfRangeException.ThrowIfNotEqual(x, y)` | `x == y` |
| `ArgumentOutOfRangeException.ThrowIfGreaterThan(x, y)` | `x <= y` |
| `ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, y)` | `x < y` |
| `ArgumentOutOfRangeException.ThrowIfLessThan(x, y)` | `x >= y` |
| `ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(x, y)` | `x > y` |

The classes of these methods are declared in the framework as exception classes, but the methods don't need to be, and the rule on symbols with no source doesn't apply to these calls. The argument *x* of `ThrowIfNull` has the type `object?`: its type before the conversion to `object` must be a class, an interface, `string`, an array, a delegate type or a nullable value type. A closure type is a trait, as a class (see the [Closures](#closures) section), and a `Func` type is a Dafny function type, whose values are never `null`, so that the translation of `ThrowIfNull` with a `Func` value is empty. If that type cannot be `null`, the translation is empty, since the condition always holds. The methods of `ArgumentOutOfRangeException` are specified in the [Comparison Guards](#comparison-guards) section. `ThrowIfNullOrWhiteSpace` requires the framework to declare `string.IsNullOrWhiteSpace` as a framework function. Other uses of these methods, and other throw helpers, are not supported.

The calls and creations in the arguments are hoisted before the statement, and the other arguments, such as the parameter name that C# gives with `CallerArgumentExpression`, are ignored and not evaluated.

On netstandard2.0, where .NET doesn't have these methods, a compilation can declare them itself, as static members of an extension block on the exception class, such as `extension(ArgumentNullException) { public static void ThrowIfNull([NotNull] object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { ... } }`. The calls then bind to these members. A guard polyfill is a static member of an extension block of the compilation (see the [Extension Blocks](#extension-blocks) section) that satisfies all of the following:
+ The block has no *receiver*, and its *receiverType* is `System.ArgumentNullException`, `System.ArgumentException` or `System.ArgumentOutOfRangeException`.
+ The member is a method with the name of a method of the table above for that class, and the same number of parameters as the .NET method.
+ Its last parameter has the type `string?` and the `CallerArgumentExpression` attribute.
+ Each of its other parameters has the type of the corresponding parameter of the .NET method, `object?` for `ThrowIfNull`, or a type that the [Comparison Guards](#comparison-guards) section accepts for that method, such as `int` for `ThrowIfNegative`, where .NET declares a type parameter.

A call of a guard polyfill is translated as a call of the .NET method, with the same rules on the types of the arguments. The declaration of a guard polyfill is accepted and not translated, as a `GetHashCode()` method declared by a record (see the [Record Equality](#record-equality) section), and is not a dependency. The other members of its class are translated as usual, such as a private helper of the polyfill of `ArgumentOutOfRangeException` that formats a value. A member that doesn't satisfy these conditions is an ordinary extension member, and a call of it is an ordinary call.

The following is informative. The translation trusts a guard polyfill to check the condition of the .NET method and to throw its exception, as it trusts the .NET method: it checks only the signature of the polyfill, not its body. The caller information attributes of the declaration are ignored (see the [Attributes](#attributes) section), so that a member that is not a guard polyfill can still be translated.

The following is informative. Dafny then checks that the condition holds at the call, as for a precondition of the method that contains it, and knows that it holds after the call. A precondition tag that states the same condition makes it provable, and documents it for the callers.

Counterparts (see the [Token Mapping](#token-mapping) section): `assert`, the tokens of the operators and constants added by the condition, and `;`, have the call as their counterpart, and the translated arguments follow the usual rules.

An `if` statement without `else` whose condition compares a parameter or a local variable with `null`, as `<<x>> is null`, `<<x>> == null` or `null == <<x>>`, and whose branch is a `throw` statement with an exception, alone or as the only statement of a block, has an empty translation if the type of *x*, as declared, cannot be `null` and is not a value type: a class, an interface, an array, a delegate or a type parameter. The condition never holds, as for `ThrowIfNull`, and Dafny would warn about a comparison with `null` that always gives the same result (see the [Binary Operators](#binary-operators) section). The exception is not evaluated.

##### Comparison Guards

The methods of `ArgumentOutOfRangeException` compare values of one type, *T*, which is the type argument of the method, or the type of the parameters of a guard polyfill. *x* and *y* are the arguments after their conversion to *T*, so that `ThrowIfGreaterThan(<<x>>, <<y>>)` with a `long` and an `int` compares two `long` values. The methods are supported for the following types:

| *T* | `ThrowIfEqual`, `ThrowIfNotEqual` | `ThrowIfGreaterThan`, `ThrowIfGreaterThanOrEqual`, `ThrowIfLessThan`, `ThrowIfLessThanOrEqual` | `ThrowIfZero`, `ThrowIfNegativeOrZero` | `ThrowIfNegative` |
| --- | --- | --- | --- | --- |
| An integer type, `char` | Yes | Yes | Yes | Yes |
| `float`, `double`, `decimal` | Yes | Yes | Yes | No |
| `bool`, an enum | Yes | No | No | No |
| `string`, `System.Guid` | Yes | No | No | No |
| `System.TimeSpan`, `System.DateTime`, `System.DateOnly`, `System.TimeOnly` | Yes | Yes | No | No |
| `System.Int128`, `System.UInt128`, `System.Numerics.BigInteger` | Yes | Yes | No | No |

Any other combination is not supported (`UnsupportedArgumentGuard`). The type *T* must be declared by the framework, with the operator of the asserted condition.

The asserted condition is that of the table of the [Argument Guards](#argument-guards) section, where the operator is translated as in an expression of C# (see the [Binary Operators](#binary-operators) section), except for `float` and `double`:

| Method | Asserted condition for `float` and `double` |
| ------ | ------------------------------------------- |
| `ThrowIfEqual(x, y)`, `ThrowIfNotEqual(x, y)` | `!x.Equals(y)`, `x.Equals(y)`, which are translated to `!=` and `==` of Dafny |
| `ThrowIfGreaterThan(x, y)`, `ThrowIfGreaterThanOrEqual(x, y)` | `x.CompareTo(y) <= 0`, `x.CompareTo(y) < 0` |
| `ThrowIfLessThan(x, y)`, `ThrowIfLessThanOrEqual(x, y)` | `x.CompareTo(y) >= 0`, `x.CompareTo(y) > 0` |
| `ThrowIfZero(x)`, `ThrowIfNegativeOrZero(x)` | `x != 0`, `x > 0` |

The message of the unsupported feature for `ThrowIfNegative` with a `float` or a `double` suggests `ThrowIfLessThan(<<x>>, 0)`, and so does the message for a `decimal`.

The following is informative:
+ .NET compares the values with `EqualityComparer<T>.Default` and `CompareTo`, not with the operators. For the types of the first table other than `float` and `double`, both always give the same result.
+ For `float` and `double`, `Equals` and `CompareTo` consider that NaN is equal to itself and less than any other value. `ThrowIfGreaterThan(double.NaN, 1.0)` doesn't throw, although `double.NaN <= 1.0` is false.
+ `ThrowIfNegative` throws for negative zero, which the framework doesn't represent (see the [Floating Point](#floating-point) section): the condition `x >= 0` would be proved for code that throws. `ThrowIfLessThan(x, 0)` doesn't throw for negative zero, and is otherwise the same for values that are not NaN. The same applies to `decimal`.
+ `ThrowIfNegativeOrZero` doesn't throw for a NaN without sign bit. The asserted condition is false for any NaN: such code is reported, although it doesn't throw. No code that throws is accepted.
+ `string` has no ordered comparison: `CompareTo` compares strings with the rules of the current culture.
+ `mpq_t` and `mpz_t` of MpfrDotNet, `System.Version`, records and other classes are not supported. For a class, `Equals` can be different from `==`, which compares references. An `if` statement with a `throw` statement can be used instead.

#### Return Statement

```text
return <<value>>;
```

If *value* is empty, the translation result is:

```text
return;
```

Otherwise, the translation result is:

```text
result := <<value>>;
return;
```

Dafny doesn't allow a call in a `return` statement, so the value is always assigned to `result` first.

In a method that can throw (see the [Outcome Type](#outcome-type) section), `result := <<value>>;` is replaced by `result := Normal(<<value>>);`, or by the assignment of a tuple that includes the values of `out` and `ref` parameters (see the [Out and Ref Parameters](#out-and-ref-parameters) section), and *value* is not a direct position: a call or a creation in it is hoisted (see the [Call Hoisting](#call-hoisting) section). The added `Normal(` and `)` have the `return` keyword as their counterpart.

Inside a `try` statement that has a `finally` block, `return;` is replaced by the translation result specified in the [Try Statement](#try-statement) section, so that the `finally` block runs before the method returns.

Counterparts (see the [Token Mapping](#token-mapping) section): `result` and `:=` have the `return` keyword as their counterpart. Both `;` have the `;` of the C# statement as their counterpart.

#### If Statement

```text
if (<<condition>>) <<then>> else <<else>>
```

Translation result:

```text
if <<condition>>
{
    <<then>>
}
else
{
    <<else>>
}
```

*condition* is an expression of type `bool`.

*then* and *else* are statements. If *else* is empty, the translation result has no `else` part. An `else if` is translated as an `else` part that contains only an `if` statement.

#### While Statement

```text
while (<<condition>>) <<body>>
```

Translation result:

```text
while <<condition>>
{
    <<body>>
}
```

*condition* is an expression of type `bool`. If it contains calls or creations, they are hoisted as specified in the [Loop Conditions](#loop-conditions) section.

If the loop has invariants, the `while` statement has `invariant` clauses (see the [Loop Invariants](#loop-invariants) section).

The translation has no `decreases` clause, unless the loop has a call of `Loop.Decreases` (see the [Loop Termination](#loop-termination) section). Dafny attempts to guess one, and reports an error if it cannot prove that the loop terminates. This is intended, since the detection of infinite loops is one of the purposes of the toolchain. As a consequence, a loop meant to run forever, such as `while (true)` with a `break`, is reported as an error. Another exception is a loop that ends when a stopwatch reaches a limit (see the [Loops With a Time Limit](#loops-with-a-time-limit) section).

#### For Statement

```text
for (<<initializers>>; <<condition>>; <<incrementors>>) <<body>>
```

Translation result:

```text
{
    <<initializers>>
    while <<condition>>
    {
        <<body>>
        <<incrementors>>
    }
}
```

*initializers*: either a local variable declaration, translated as specified in the [Local Variable Declaration](#local-variable-declaration) section, or a list of expressions, each translated as specified in the [Expression Statement](#expression-statement) section. The outer block limits the scope of variables declared in *initializers*, as in C#.

*condition*: an expression of type `bool`. If it is empty, it is translated to `true`. If it contains calls or creations, they are hoisted as specified in the [Loop Conditions](#loop-conditions) section.

*incrementors*: each incrementor is translated as specified in the [Expression Statement](#expression-statement) section.

If the loop has invariants, the `while` statement has `invariant` clauses (see the [Loop Invariants](#loop-invariants) section). They are checked after *initializers*, and after each iteration, after *incrementors*.

*body* must not contain a `continue` statement that applies to this loop, since in the translation `continue` would skip the incrementors. A `continue` statement in a nested loop is supported.

The comments on termination in the [While Statement](#while-statement) section also apply.

Counterparts (see the [Token Mapping](#token-mapping) section): the outer braces and `while` have the `for` keyword as their counterpart, so that an error on the termination of the loop is reported on `for`. If *condition* is empty, `true` also has the `for` keyword as its counterpart.

#### Foreach Statement

```text
foreach (<<type>> <<name>> in <<collection>>) <<body>>
```

*type* is ignored: the type of the iteration variable is obtained from the semantic model, so that `var` is supported, and translated as specified in the [Types](#types) section. *name* is an identifier, or a deconstruction, as in `foreach (var (a, b) in pairs)`. For a deconstruction, the iteration variable is a temporary variable (see the [Temporary Variables](#temporary-variables) section), and the deconstruction is translated at the beginning of *body*, as specified in the [Deconstruction](#deconstruction) section. `ref` iteration variables and `await foreach` are not supported.

The type of *collection*, as given by the semantic model, must be one of the following, which have a known number of elements:
+ A single-dimensional array type (see the [Arrays](#arrays) section).
+ `ReadOnlySpan<T>` and `Span<T>` (see the [Spans](#spans) section).
+ A class or a readonly structure declared in the [CAWD framework](#cawd-framework), such as `string`, `List<T>` or `ImmutableArray<T>`, that the framework manifest lists as a collection. The framework declares in the trait of the class, or in the datatype of the structure, a function with the fixed name `Elements`, with no parameter, which returns the elements of the collection, in the order of enumeration, as a `seq` of the element type. A class of the compilation that derives, at any depth, from such a class, such as a class derived from `Dictionary<TKey, TValue>`, is a framework collection too: its trait extends the trait of its framework base (see the [Class](#class) section), whose `Elements` function it inherits.

*collection* can also be a LINQ chain or a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), which is translated as a collection that is not an array, with its sequence in place of `<<collection>>.Elements()` (see the [LINQ](#linq) section).

Other types are not supported, including `IEnumerable<T>`, other than a sequence parameter, and the other interfaces, since an implementation can produce its elements on demand, without end, and classes of the compilation that provide their own enumeration. The element type must be supported. For example, `Dictionary<TKey, TValue>` can be enumerated if the framework declares it as a collection, and `KeyValuePair<TKey, TValue>` as a readonly structure (see the [Readonly Structures](#readonly-structures) section). The conversion from the element type to the type of the iteration variable must be an implicit conversion supported as specified in the [Expressions](#expressions) section: C# allows an explicit conversion there, which is not supported.

The `foreach` statements of a method or a constructor are numbered from 1, in the order of the source, and *k* is the number of the translated statement. For a collection that is not an array, the translation result is:

```text
{
    var q_<<k>>: seq<<<elementType>>> := <<collection>>.Elements();
    var j_<<k>>: int := 0;
    while j_<<k>> < |q_<<k>>|
    {
        var <<#name>>: <<type>> := q_<<k>>[j_<<k>>];
        j_<<k>> := j_<<k>> + 1;
        <<body>>
    }
}
```

For an array, the translation result is:

```text
{
    var q_<<k>>: <<arrayType>> := <<collection>>;
    var j_<<k>>: int := 0;
    while j_<<k>> < ArrayLength(q_<<k>>) as int
    {
        var <<#name>>: <<type>> := q_<<k>>[j_<<k>>];
        j_<<k>> := j_<<k>> + 1;
        <<body>>
    }
}
```

For a span, the translation result is the form of an array, where *arrayType* is the span type, `ArrayLength(q_<<k>>) as int` is replaced by `q_<<k>>.<<#getLength>>() as int`, and `q_<<k>>[j_<<k>>]` by `q_<<k>>.<<#getItem>>(j_<<k>> as int32)`, the calls of the framework functions `get_Length` and `get_Item(System.Int32)` of the span. As for an array, each element is read when the loop reaches it.

Here *elementType* is the element type of the collection and *arrayType* the type of *collection*, translated as specified in the [Types](#types) section. `<<#name>>` is the hash of the iteration variable, with the `v_` prefix, and *type* is its type. If the conversion from the element type to *type* is not an identity conversion, `q_<<k>>[j_<<k>>]` is converted as specified in the [Expressions](#expressions) section. *collection* is evaluated once, before the loop: its calls and creations are hoisted before the declaration of `q_<<k>>`, and translated in place if *collection* is itself a call. The names `q_` and `j_` followed by a decimal number cannot clash with hashed identifiers, and are not stored in `IdentifiersHashTable`.

*body* is a statement, translated as a block if it is not one. It can contain `break` and `continue` statements that apply to the `foreach` statement: `j_<<k>>` is incremented before *body*, so `continue` doesn't skip the increment.

If the loop has invariants, or if an invariant of a loop nested in *body* reads its position, the `while` statement has `invariant` clauses (see the [Loop Invariants](#loop-invariants) section).

The following is informative:
+ Dafny proves that the loop terminates, since `j_<<k>>` increases up to a bound that doesn't change: the length of the sequence, or the length of the array, which never changes.
+ The length of a Dafny array or sequence is an unbounded `int`. For an array, the condition uses `ArrayLength` (see the [Array Length](#array-length) section), whose postcondition tells Dafny that the length fits in an `int32`, as in C#. For a collection, the framework declares `Elements` with the same guarantee (see the Requirements of the Translation Library section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). Without it, a loop invariant could not exclude an overflow of a counter that is bounded by the number of elements, such as `count = count + 1` for each element.
+ If *collection* can be `null`, Dafny reports an error if it cannot prove that it is not `null`.
+ For an array, C# reads each element when the loop reaches it, so a change to a later element in *body* is visible, and the translation reads `q_<<k>>[j_<<k>>]` at each iteration in the same way. The same holds for a span over an array. For other collections, the translation iterates over the elements as they were when the loop started. C# throws `InvalidOperationException` instead if the collection is modified during the loop, which is always an error in the code. The translation doesn't represent this exception, and the method is not considered to throw because of it: the verification doesn't detect such a modification, which is a known limit.
+ The enumerator of a framework collection, and its `Dispose` method, have no effect that the translation needs to represent, so they are not translated.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ The outer braces, `while`, its condition and the statement that increments `j_<<k>>` have the `foreach` keyword as their counterpart, so that an error on the termination of the loop is reported on `foreach`.
+ The declarations of `q_<<k>>` and `j_<<k>>`, apart from the translated *collection*, have *collection* as their counterpart. `.Elements()` has *collection* as its counterpart.
+ The declaration of `<<#name>>` has *name* as its counterpart, and `q_<<k>>[j_<<k>>]` has the `in` keyword.

#### Break and Continue Statements

```text
break;
```

```text
continue;
```

The translation result is identical. These statements must apply to a `while`, `do`, `for` or `foreach` statement, except a `break` statement that applies to a `switch` statement (see the [Do Statement](#do-statement) and [Switch Statement](#switch-statement) sections). A `break` or `continue` statement in a `try` block or a `catch` block must not apply to a loop outside that `try` statement if the `try` statement has a `finally` block, since the `finally` block would not run.

#### Throw Statement

```text
throw <<exception>>;
```

If the type of *exception*, as given by the semantic model, is `System.ArgumentException` or a type that derives from it, the translation result is `assert false;`, and *exception* is ignored: no Dafny code is generated for it, so it can be any expression, including a creation of an exception class that is not declared in the framework.

`assert false;` requires Dafny to prove that the statement cannot be reached. An `ArgumentException` reports that a precondition is not met, as the C#V Analyzer Specification assumes. The preconditions of the method must make the `throw` statement unreachable: typically, the statement is in a guard clause that checks a precondition, such as `if (x < 0) throw new ArgumentOutOfRangeException(nameof(x));` with a precondition `x >= 0`. If no precondition covers the check, Dafny reports that the assertion might not hold, on the `throw` statement. This applies even in a `try` statement whose `catch` clauses would handle the exception.

Otherwise, *exception* is evaluated into a temporary variable, with the statement `var <<temporary>>: <<type>> := <<exception>>;`, as for a hoisted call (see the [Temporary Variables](#temporary-variables) section). *type* is the type of *exception*, translated as specified in the [Types](#types) section, without a `?`: Dafny reports an error if it cannot prove that *exception* is not `null`, where C# would throw a `NullReferenceException`. The type must be `System.Exception` or a class that derives from it. The statement is followed by an exception exit, with `<<temporary>>` as *exception* (see the [Exception Exits](#exception-exits) section). Calls and creations in *exception* are hoisted before the statement, or translated in place if *exception* is itself a call or a creation.

*exception* can be empty only in a `catch` block (see the [Try Statement](#try-statement) section).

A throw expression, such as in `x ?? throw new ArgumentNullException(nameof(x))` or `c ? a : throw new InvalidOperationException()`, is translated as a `throw` statement in the branch where it is evaluated (see the [Throw Expression](#throw-expression) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result, outside the translated *exception*, have the `throw` keyword as their counterpart.

#### Try Statement

```text
try <<block>> <<catches>> finally <<finally>>
```

*block* and *finally* are blocks. *catches* contains zero or more `catch` clauses, and `finally <<finally>>` is optional. A `try` statement has at least one `catch` clause or a `finally` block. Each `catch` clause has the form:

```text
catch (<<type>> <<name>>) when (<<filter>>) <<handler>>
```

*type* is optional, with the parentheses: a `catch` clause without a type handles all exceptions, as with `System.Exception`. If present, *type* must be `System.Exception` or a class that derives from it. *name* is optional. `when (<<filter>>)` is optional: *filter* is an expression of type `bool`, which must not contain a call of a method that can throw (see the [Throwing Methods](#throwing-methods) section) nor a throw expression. *handler* is a block.

The `try` statements of a method or a constructor are numbered from 1, in the order of the source, and *k* is the number of the translated statement. Translation result:

```text
var e_<<k>>: <<#exception>>? := null;
var w_<<k>>: bool := false;
label l_<<k>>:
{
    <<block>>
}
label d_<<k>>:
{
    <<catchClauses>>
}
<<finally>>
if e_<<k>> != null
{
    <<exit>>
}
if w_<<k>>
{
    <<returnExit>>
}
```

Here `<<#exception>>` is the trait of `System.Exception` (see the [Outcome Type](#outcome-type) section). `e_<<k>>` holds the exception being propagated, and `w_<<k>>` is true when a `return` statement is pending. The names `e_`, `w_`, `l_` and `d_` followed by a decimal number cannot clash with hashed identifiers, since a hash has 16 hexadecimal characters. They are not stored in `IdentifiersHashTable`.

`var w_<<k>>`, `if w_<<k>>` and its block are written only if the statement has a `finally` block. `label d_<<k>>` and its block are written only if the statement has `catch` clauses.

*catchClauses*: the `catch` clauses, in order, as an `if` statement with an `else if` part for each clause after the first:

```text
if e_<<k>> != null && e_<<k>> is <<type>>
{
    var r_<<k>>: <<#exception>> := e_<<k>>;
    var <<#name>>: <<type>> := e_<<k>> as <<type>>;
    e_<<k>> := null;
    <<handler>>
}
```

*type* is translated as specified in the [Types](#types) section, without a `?`. For a clause without a type, or with the type `System.Exception`, the condition is `e_<<k>> != null`, and the declaration of `<<#name>>` has no `as`. If *name* is empty, the declaration of `<<#name>>` is not written. `<<#name>>` is the hash of the variable, with the `v_` prefix. `r_<<k>>` keeps the handled exception, for `throw;`. As in C#, at most one `catch` clause handles an exception, the first one whose type matches and whose filter, if any, is true.

If a clause has a filter, the clauses are written as consecutive `if` statements rather than as an `else if` chain: a clause that handles the exception assigns `null` to `e_<<k>>`, so that the conditions of the following clauses are false, and an exception exit in its handler leaves the block `d_<<k>>`. A clause with a filter is translated as follows:

```text
if e_<<k>> != null && e_<<k>> is <<type>>
{
    var <<#name>>: <<type>> := e_<<k>> as <<type>>;
    <<filterStatements>>
    if <<filter>>
    {
        var r_<<k>>: <<#exception>> := e_<<k>>;
        e_<<k>> := null;
        <<handler>>
    }
}
```

*filterStatements* are the statements of the temporary variables of *filter* (see the [Call Hoisting](#call-hoisting) section), which run only when the type matches, as C# evaluates a filter only in that case. *filter* is translated as specified in the [Expressions](#expressions) section, where *name* is the variable declared above. If *name* is empty, its declaration is not written, and for a clause without a type, or with the type `System.Exception`, the condition and the declaration are written as for a clause without a filter. A clause without a filter, among clauses with filters, is translated as above, without *filterStatements*, and with `true` as *filter*, so that its block contains the statements of the nested `if` block directly.

The following is informative. C# evaluates the filters of a `try` statement before the `finally` blocks of the `try` statements nested in its `try` block run, while the translation evaluates them after. The difference is visible only if a filter reads state that such a `finally` block modifies. A filter such as `args is not OutOfMemoryException` is useful in the translation too, since the framework can exit with an `OutOfMemoryException`, for example when a concatenation would exceed the maximum length of a string.

*exit* is the exception exit of the `try` statement itself, with `e_<<k>>` as *exception* (see the [Exception Exits](#exception-exits) section): an exception that no `catch` clause handled, or that a `catch` block threw, leaves the statement after the `finally` block.

In *block* and in the `catch` blocks, the following points are translated differently, unless they are inside a nested `try` statement, whose own rules apply:
+ An exception exit in *block* gives `e_<<k>> := <<exception>>; break l_<<k>>;`. The `catch` clauses are then tested.
+ An exception exit in a `catch` block gives `e_<<k>> := <<exception>>; break d_<<k>>;`. The `finally` block then runs, and the exception leaves the statement.
+ `throw;` is an exception exit with `r_<<k>>` as *exception*, where *k* is the number of the innermost `try` statement that has a `catch` block that contains it.
+ If the statement has a `finally` block, a `return` statement gives `w_<<k>> := true; break l_<<k>>;` in *block*, and `w_<<k>> := true; break d_<<k>>;` in a `catch` block, after the assignment of `result` if it returns a value (see the [Return Statement](#return-statement) section). The `catch` clauses are not tested, since `e_<<k>>` is `null`.

*returnExit* is the translation of `return;` at the position of the `try` statement: `return;`, or the translation above for an enclosing `try` statement that has a `finally` block, so that all the `finally` blocks run before the method returns.

*finally* is translated as a block, and its exception exits are those of the position of the `try` statement: an exception thrown in the `finally` block replaces the exception being propagated, as in C#.

The following is informative. Dafny knows nothing of a propagated exception beyond its type (see the [Calls of Throwing Methods](#calls-of-throwing-methods) section), so it cannot prove which `catch` clause handles it: each `catch` block is verified as reachable, and so is the path where no `catch` clause matches.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ The tokens of the translation result outside entities have the `try` keyword as their counterpart.
+ The `if` of a `catch` clause and its condition have the `catch` keyword of the clause as their counterpart, the declaration of `r_<<k>>` and the assignment `e_<<k>> := null;` too. The `if` of a filter has the `when` keyword as its counterpart, and the translated *filter* follows the usual rules. The declaration of `<<#name>>` has *name* as its counterpart, or the `catch` keyword if *name* is empty.
+ The statements added for exception exits and `return` statements in *block* and in the `catch` blocks have the `throw` or `return` keyword, or the call, as their counterpart, as outside a `try` statement.

#### Do Statement

```text
do <<body>> while (<<condition>>);
```

Translation result:

```text
label dw_<<k>>:
{
    label dc_<<k>>:
    {
        <<body>>
    }
    while <<condition>>
    {
        <<body>>
    }
}
```

The `do` statements of a method or a constructor are numbered from 1, in the order of the source, and *k* is the number of the translated statement. *body* is translated twice: the first copy is the first iteration, which C# runs before testing *condition*, and the second copy is the body of the loop. *condition* is an expression of type `bool`. If it contains calls or creations, they are hoisted as specified in the [Loop Conditions](#loop-conditions) section: the first copy of their statements is written after the block `dc_<<k>>`, before `while`.

In the first copy of *body*, a `break` statement that applies to the `do` statement is translated to `break dw_<<k>>;`, and a `continue` statement that applies to it to `break dc_<<k>>;`, which goes to the evaluation of *condition*. In the second copy, they are translated as in a `while` statement. The names `dw_` and `dc_` followed by a decimal number cannot clash with hashed identifiers.

If the loop has invariants, the `while` statement has `invariant` clauses, which Dafny checks after the first copy of *body* and after each iteration of the second copy (see the [Loop Invariants](#loop-invariants) section).

The following is informative. Dafny cannot guess a termination measure for a loop whose condition is `first || <<condition>>`, which would avoid the copy. With the copy, the loop is a `while` statement, and the comments on termination of the [While Statement](#while-statement) section apply. An error in *body* can be reported twice, once for each copy, at the same C# location.

Counterparts (see the [Token Mapping](#token-mapping) section): the labels, the braces and `while` have the `do` keyword as their counterpart. Both copies of *body* have the C# *body* as their counterpart.

#### Loop Invariants

A loop invariant is a call of the `Invariant` method of the helper class `CSharpV.Contracts.Loop`, which the source generator of the `C-Sharp-V.LoopInvariant` package adds to a compilation that uses C# 14 or later:

```text
Loop.Invariant(<<condition>>);
```

The generated class is:

```csharp
namespace CSharpV.Contracts;

[GeneratedCode("C-Sharp-V.LoopInvariant", "<<version>>")]
internal static class Loop
{
    [Conditional("CSHARPV_NEVER_DEFINED")]
    public static void Invariant(bool condition)
    {
    }

    [Conditional("CSHARPV_NEVER_DEFINED")]
    public static void Decreases(long value, params long[] nextValues)
    {
    }

    extension<T>(IReadOnlyCollection<T> source)
    {
        public int Position => throw new InvalidOperationException("Position is defined only in loop invariants.");
    }

    extension(string source)
    {
        public int Position => throw new InvalidOperationException("Position is defined only in loop invariants.");
    }

    extension<T>(ReadOnlySpan<T> source)
    {
        public int Position => throw new InvalidOperationException("Position is defined only in loop invariants.");
    }
}
```

The class is recognized from the semantic model, by all of the following, and not by its assembly, since each assembly has its own copy:
+ It is a static class, not nested in another type, whose full name is `CSharpV.Contracts.Loop`.
+ It has the attribute `System.CodeDom.Compiler.GeneratedCodeAttribute`, whose first argument is `"C-Sharp-V.LoopInvariant"`. The second argument, the version of the generator, is ignored.

An *invariant call* is a call of its static method `Invariant`, with one parameter of type `bool`, that returns `void`. A *decreases call* is a call of its static method `Decreases`, with the parameters above, that returns `void` (see the [Loop Termination](#loop-termination) section). A *position read* is a read of the extension property `Position`, of type `int`, of one of its extension blocks (see the [Extension Blocks](#extension-blocks) section). A class that doesn't satisfy these rules, such as a class named `Loop` declared by the user without the attribute, is translated as any other class, and so are the calls of its methods.

The generated syntax tree of the class is not translated (see the [Generated Code](#generated-code) section). The invariant calls, the decreases calls and the position reads are translated as specified in this section, not as uses of generated members, and the class gives no declaration.

The following is informative:
+ The `Conditional` attribute names a symbol that is never defined: the compiler removes the invariant calls and the decreases calls, including the evaluation of their arguments, so that they have no cost at runtime and `Position` is never evaluated. The calls remain in the syntax tree and in the semantic model.
+ C# binds a position read only on a value of a type that converts to one of the receivers: arrays, `ReadOnlySpan<T>` and `Span<T>` bind to the `ReadOnlySpan<T>` block, `string` to its own block, and the framework collections to the `IReadOnlyCollection<T>` block. A sequence parameter, of type `IEnumerable<T>`, has no `Position`. If the type of a value has its own member named `Position`, C# binds to that member, which is not a position read.
+ The property is named `Position` rather than `Index`: C# would report a read of `Index` as ambiguous (CS9339) with the extension method `System.Linq.Enumerable.Index` of .NET 9 in a file that imports `System.Linq` in the same scope as `CSharpV.Contracts`.

##### Placement of Invariants

The invariant calls of a loop are expression statements of its body, which must be a block:
+ For a `while`, `for` or `foreach` statement, the invariant calls that are the first statements of the block.
+ For a `do` statement, the invariant calls that are the last statements of the block.

A decreases call can be among them, at any place: before, between or after the invariant calls. Below, *body* is also translated without it.

An invariant call that is not one of the invariant calls of a loop is not supported (`MisplacedLoopInvariant`): a call after another statement of the body of a `while`, `for` or `foreach` statement, a call followed by another statement in the body of a `do` statement, a call that is the body of a loop without a block, and a call anywhere else, such as in a block nested in the body or outside a loop.

Each invariant call of a loop gives an `invariant` clause of the `while` statement of the translation of the loop, in the order of the source, and gives no statement in the body. For a `while` statement, the translation result is:

```text
while <<condition>>
    invariant <<invariant1>>
    ...
    invariant <<invariantN>>
{
    <<body>>
}
```

where *body* is translated without its invariant calls. The `while` statements that translate `for`, `foreach` and `do` statements get their clauses in the same way (see the [For Statement](#for-statement), [Foreach Statement](#foreach-statement) and [Do Statement](#do-statement) sections). For a `do` statement, the invariant calls give no statement in either copy of *body*. For a `foreach` statement, the clauses of the bounds of its index come first (see the [Loop Position](#loop-position) section).

##### Conditions of Invariants

Each *invariant* is the *condition* of its call, translated as a condition of a contract (see the [Conditions](#conditions) section): nothing can be hoisted from it, and a condition that contains a call, a creation or a pattern variable, other than the calls and the reads that the Conditions section allows, is not supported (`ConditionNeedsHoisting`). Its parameters and local variables are translated as in the body of the method. `result` and `old` have no special meaning: an invariant is code, bound as any other expression of the method.

Every local variable that *condition* uses, other than the parameters of its lambdas, must be in scope at the head of the translated `while` statement: it must be declared outside the loop statement, or in the initializers of a `for` statement. Otherwise, the invariant is not supported (`LoopInvariantOutOfScope`). This excludes:
+ The iteration variable of the `foreach` statement: the invariant is checked between two elements, before the first one and after the last one, when there is no current element.
+ A local variable declared in the body of a `do` statement, before its invariant calls: the invariant is at the head of the translated `while` statement, where the variables of the body are not in scope.
+ A pattern variable declared in the condition of the loop, such as `n` in `while (o is Node n)`: the invariant is checked before the condition is evaluated. The first time, `n` has no value, and the following times, it still holds the value of the previous iteration.

A local variable declared before the loop, including in the body of an enclosing loop, the iteration variable of an enclosing `foreach` statement, and a pattern variable declared in the condition of an enclosing loop are in scope.

The following is informative:
+ Dafny checks that each invariant holds when the loop is reached and after each iteration, and assumes it, with the negation of the condition, after the loop. In the body and after the loop, Dafny knows of the variables and fields that the body modifies only what the invariants state.
+ The invariant is the condition of the call, not the condition combined with the condition of the loop. For `while`, `for` and `foreach`, the call is placed where the condition of the loop is true, but the invariant must also hold when the loop exits: in `for (int i = 0; i < n; i++)`, the invariant is `i <= n`, not `i < n`.
+ For a `do` statement, Dafny checks the invariants after the first copy of *body*, so that an invariant doesn't need to hold before the first iteration.
+ If the condition of the loop contains hoisted calls, their statements are written before the loop and at the end of the body (see the [Loop Conditions](#loop-conditions) section), and the invariants are checked after them: an invariant must hold in the state that these calls leave.
+ Dafny doesn't check the invariants at a `break` statement. A `continue` statement goes to the head of the loop, where Dafny checks them.

##### Loop Termination

A decreases call states why a loop ends, when Dafny cannot guess it:

```text
Loop.Decreases(<<value1>>, ..., <<valueN>>);
```

The decreases call of a loop is the one that is among its invariant calls, or in their place if the loop has none (see the [Placement of Invariants](#placement-of-invariants) section). A decreases call anywhere else is not supported (`MisplacedLoopInvariant`). The following is not supported either (`UnsupportedLoopTermination`):
+ A second decreases call of the same loop.
+ A decreases call of a `foreach` statement, which always ends.
+ A decreases call whose second argument is an array, rather than the values themselves.
+ A decreases call with a value whose type is not an integer type, such as `char`, or a type that has its own conversion to `long`.

The `while` statement of the translation of the loop has the following clause, after its `invariant` clauses:

```text
decreases <<value1>>, ..., <<valueN>>
```

Each *value* is the argument of the call, before its implicit conversion to `long`: its type is an integer type that C# converts to `long`. It is translated as the condition of an invariant, with the same rules on what it can contain and on the variables that it can use (see the [Conditions of Invariants](#conditions-of-invariants) section, `ConditionNeedsHoisting` and `LoopInvariantOutOfScope`), except that it cannot contain a position read (`MisplacedLoopPosition`).

The elapsed checks of a loop that has a decreases call are translated as any other expression, and the clause above is the only `decreases` clause of the loop (see the [Loops With a Time Limit](#loops-with-a-time-limit) section).

The following is informative:
+ Dafny evaluates the values each time the condition of the loop is evaluated, as the invariants. With one value, it checks, for each iteration after which the condition is evaluated again, that the value was at least 0 at the start of the iteration, and is lower at its end. The value can be negative after the last iteration.
+ With several values, Dafny compares them in order: the first value that changes must decrease and satisfy the rule above, and those after it can have any value. In a loop where `j` starts again each time `i` decreases, `Loop.Decreases(i, j)` is proved, and `Loop.Decreases(i + j)` is not.
+ Nothing is checked for an iteration that ends with a `break` statement. A `continue` statement goes to the evaluation of the condition, where the values are checked. For a `for` statement, they are checked after *incrementors*.
+ For a `do` statement, the clause applies from the second iteration, since the first one is the first copy of *body*.
+ An operation on `int` values that can overflow is reported as an error, as in an invariant. A conversion of an operand avoids it: `(long)left + right`.
+ If the condition of the loop contains hoisted calls (see the [Loop Conditions](#loop-conditions) section), Dafny doesn't know in the body that the condition was true, so that the condition gives no lower bound. The loop can be written with the condition in the body: `while (true) { Loop.Decreases(i); if (i <= 0 || watch.Elapsed >= limit) break; ... }`.
+ `double` is not supported: a value that is halved in each iteration decreases, but never reaches 0.

Counterparts (see the [Token Mapping](#token-mapping) section): `decreases` and the commas have the call as their counterpart, and each *value* follows the usual rules. Dafny reports a value that doesn't decrease, or that has no lower bound, on the value or on the call.

##### Loop Position

A position read is written `<<receiver>>.Position`. It is supported only in the *condition* of an invariant call of a loop (`MisplacedLoopPosition` otherwise). *receiver* is not evaluated and not translated: it designates a `foreach` statement. It must be a *name chain*, one of:
+ A name, as given by the semantic model, of a local variable, a parameter, a field or a property, or `this`.
+ A member access `<<chain>>.<<name>>`, where *chain* is a name chain or the name of a type, and *name* is the name of a field or a property.

An invocation, an element access, a null-conditional access, a cast, `base` or any other expression is not a name chain. The *symbols* of a name chain are the symbols of its names, from left to right, without `this` and without the type that qualifies a static member, so that `values` and `this.values` have the same symbols, and so do `Stored` and `Shape.Stored`.

The position read refers to the innermost `foreach` statement, among those that enclose the position read in the same method, constructor, accessor, local function or lambda, whose *collection*, without its conversions, is a name chain with the same symbols as *receiver*, in the same order. A *receiver* that is not a name chain, or that matches no enclosing `foreach` statement, is not supported (`UnsupportedLoopPositionReceiver`).

If *k* is the number of that `foreach` statement (see the [Foreach Statement](#foreach-statement) section), the position read is translated to:
+ `(j_<<k>> as int32)` in an invariant of that `foreach` statement.
+ `((j_<<k>> - 1) as int32)` in an invariant of a loop nested in its body, at any depth.

The `while` statement that translates the `foreach` statement gets the following clause before its other `invariant` clauses, if it has invariant calls, or if a position read in an invariant of a loop nested in its body refers to it:

```text
    invariant 0 <= j_<<k>> <= <<length>>
```

Here *length* is the length of the condition of the `while` statement: `|q_<<k>>|` for a collection that is not an array, `ArrayLength(q_<<k>>) as int` for an array, and `q_<<k>>.<<#getLength>>() as int` for a span.

The following is informative:
+ Both translations are the number of elements processed before the current iteration. At the head of the `foreach` statement, this is `j_<<k>>`, the number of completed iterations. In the body, `j_<<k>>` has already been incremented for the current element (see the [Foreach Statement](#foreach-statement) section), and the current element is not counted until its iteration completes.
+ Dafny proves the bounds from the condition of the loop and the increment of `j_<<k>>`. They come first, so that Dafny knows them when it checks the conversions `as int32` of the following clauses, which need the value to fit in an `int32`: the length of an array, of a span, and of the elements of a collection fits in an `int32` (see the [Foreach Statement](#foreach-statement) section). In a nested loop, `j_<<k>>` is at least 1, since it has been incremented, and the body of the nested loop doesn't modify it.
+ For a framework collection, a getter such as `get_Count` of `List<T>` ensures that its result is the length of `Elements()`, which relates the bounds to `Count`. `q_<<k>>` holds the elements as they were when the loop started: a condition that uses `Count` after the loop also needs that the collection didn't change, which Dafny knows only if the body calls no method that can modify it (see the [Frame](#frame) section).

Counterparts (see the [Token Mapping](#token-mapping) section):
+ `invariant` has the invariant call as its counterpart, and the tokens of the translated *condition* follow the usual rules.
+ The tokens of a translated position read have the position read as their counterpart.
+ The clause of the bounds has the `foreach` keyword as its counterpart.

#### Switch Statement

```text
switch (<<value>>) { <<sections>> }
```

Each section has one or more labels, followed by statements. A label is `case <<pattern>>:`, `case <<pattern>> when <<guard>>:` or `default:`. *pattern* is translated as specified in the [Patterns](#patterns) section, and *guard* is an expression of type `bool`. `goto case` and `goto default` are not supported. A section with several labels must not declare pattern variables, which C# would not let it use.

The `switch` statements of a method or a constructor are numbered from 1, in the order of the source, and *k* is the number of the translated statement. Translation result:

```text
var <<temporary>>: <<type>> := <<value>>;
label sw_<<k>>:
{
    <<tests>>
}
```

Here *temporary* is a temporary variable (see the [Temporary Variables](#temporary-variables) section), and *type* is the type of *value*. *tests* tests the sections in the order of the source, except that the `default` section, if any, comes last, as in C#. For each section, the test is:

```text
var <<test>>: bool := <<condition>>;
if <<test>>
{
    <<bindings>>
    <<test>> := <<guard>>;
}
if <<test>>
{
    <<statements>>
}
else
{
    <<nextTests>>
}
```

Here *test* is a temporary variable, *condition* and *bindings* are the condition and the bindings of *pattern*, tested against *temporary* (see the [Patterns](#patterns) section), and *nextTests* contains the tests of the following sections. The pattern variables of the label, if any, are declared before *test*, without a value, as for an `is` expression (see the [Is Pattern Expression](#is-pattern-expression) section). The first `if` statement is written only if the label has bindings or a *guard*, and the assignment of *guard* only if it has a *guard*. For a section with several labels, *condition* is the conditions of its labels, joined with `||`, and the section has no *guard*. For the `default` section, the test is only *statements*. If there is no `default` section, the last `else` part is empty and is not written. The statements of temporary variables of *condition*, *bindings* and *guard* are written immediately before the statement that uses them, so that a pattern or a guard is evaluated only if the previous sections don't match.

*statements*: the statements of the section, translated in order. A `break` statement that applies to the `switch` statement, including the `break` that usually ends a section, is translated to `break sw_<<k>>;`. A `continue` statement applies to the enclosing loop, as in C#. C# doesn't allow the end of a section to be reached, so there is no fall-through to translate. The name `sw_` followed by a decimal number cannot clash with hashed identifiers.

A `break` statement that applies to a `switch` statement and that is in a `try` block or a `catch` block of a `try` statement inside the `switch` statement must not leave a `try` statement that has a `finally` block, as for loops (see the [Break and Continue Statements](#break-and-continue-statements) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the declaration of *temporary* and the label have the `switch` keyword as their counterpart, apart from the translated *value*. The tokens of each test outside entities have the `case` or `default` keyword of the label as their counterpart.

#### Using Statement

```text
using (<<resource>>) <<body>>
```

```text
using <<declaration>>;
```

*resource* is a local variable declaration, or an expression. In the second form, a using declaration, *declaration* is a local variable declaration, and *body* is the rest of the enclosing block, after the declaration. `await using` is specified in the [Await Using](#await-using) section.

The type of the resource must be a class or an interface that implements `System.IDisposable`, declared in the [CAWD framework](#cawd-framework). The `Dispose` method that C# calls is obtained from the semantic model. A resource of type `mpq_t` or `mpz_t` of MpfrDotNet has no disposal (see the [Exact Rational Disposal](#exact-rational-disposal) section).

A `using` statement is translated to the declaration of the resource, followed by the translation of the `try` statement `try <<body>> finally { <<disposal>> }` (see the [Try Statement](#try-statement) section). The declaration of the resource is:

```text
var <<#name>>: <<type>> := <<value>>;
```

For a declaration, `<<#name>>` is the hash of the declared variable, with the `v_` prefix, and *value* its initializer. For an expression, `<<#name>>` is a temporary variable (see the [Temporary Variables](#temporary-variables) section) and *value* is the expression. *disposal* is a call of the `Dispose` method on the resource, written as an expression statement (see the [Expression Statement](#expression-statement) section). If the type of the resource can be `null`, the call is in `if <<#name>> != null { ... }`, as in C#. A declaration with several declarators gives nested `using` statements, one for each declarator, in order. A `using` statement is numbered as a `try` statement.

The resource variable cannot be assigned, as in C#.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the `try` statement and of *disposal* that have no other counterpart have the `using` keyword as their counterpart.

#### Loops With a Time Limit

A loop that waits for something, and gives up when a stopwatch reaches a limit, ends because time passes, which Dafny doesn't know. The translation of such a loop has a ghost variable, the number of times that the limit can still be found not reached. This number exists, since the stopwatch runs and the limit doesn't change, but its value is not known.

An *elapsed check* is an expression of type `bool` that compares `<<watch>>.Elapsed`, the property of `System.Diagnostics.Stopwatch`, with a *limit*, with the operator `>=`, `>`, `<` or `<=`, on either side. It is one of:
+ The comparison.
+ The call of a method whose body is only the comparison, with `!` operators or not, as an expression body or a `return` statement. The method has a source in the compilations of the list, is not virtual, abstract, an override, generated or unverified, and has no argument guard before the `return` statement. In the comparison, *watch* is a parameter, or `<<parameter>> ?? throw <<exception>>`, and the limit is a parameter, or a limit without parameter, local variable or `this`. The *watch* and the *limit* of the check are the arguments, or the receiver of a member of an extension block. The call is translated as any other call.

An elapsed check applies to a `while`, `do` or `for` statement if all of the following are true. Otherwise, the loop is translated as if the check were any other expression.
+ The loop has no decreases call (see the [Loop Termination](#loop-termination) section).
+ *watch* is a local variable declared before the loop statement, in the same method, local function or lambda, with the initializer `Stopwatch.StartNew()`. In the whole member, the variable is used only to read a property of the stopwatch, or as the *watch* of an elapsed check that is a call, and is not captured by a local function or a lambda. No code can then stop, restart or replace the stopwatch.
+ *limit* doesn't change during the loop. It is one of:
  * A constant, or a default value.
  * A static readonly field, or a readonly field of `this`, unless the loop is in a constructor, in an `init` accessor or in the initializer of a field.
  * A local variable declared before the loop, or a parameter of the method, local function or lambda that contains the loop, other than a `ref`, `out` or `in` parameter, that the loop doesn't assign and that no local function or lambda captures.
  * A call of a framework function that reads no mutable state, or an operator or a conversion, whose operands satisfy these rules, such as `TimeSpan.FromSeconds(5)`.
+ The framework declares the field `MaxValue` of the type of *limit*.
+ The check is evaluated in every iteration. It is one of:
  * The condition of the loop, or an operand of `&&` in it, with `!` operators or not, where the loop ends when the limit is reached.
  * The condition of an `if` statement that is a statement of the body of the loop, or its operand that is evaluated first, through the operators `!`, `&&` and `||`. No `continue` statement that applies to the loop is in the statements before the `if` statement.

The loops of a method or a constructor with elapsed checks are numbered from 1, in the order in which they are written, and *k* is the number of the loop. The following declaration is written before the loop, after the initializers of a `for` statement, and before the label `dw_` of a `do` statement:

```text
ghost var lc_<<k>>: nat := *;
```

The `while` statement has a `decreases` clause, after its `invariant` clauses. If no check is in the condition of the loop, it is:

```text
decreases lc_<<k>>
```

Otherwise, where *condition* is the translated condition of the `while` statement, it is:

```text
decreases if <<condition>> then lc_<<k>> + 1 else 0
```

The value of an elapsed check is a temporary variable, since the read of `Elapsed` is hoisted. The following statement is written after it, each time the check is written, with `!<<temporary>>` if the check is true when the limit is reached, and `<<temporary>>` otherwise:

```text
if !<<temporary>>
{
    assert <<limit>> < <<MaxValue>>;
    assume {:axiom} lc_<<k>> > 0;
    lc_<<k>> := lc_<<k>> - 1;
}
```

*MaxValue* is the field `MaxValue` of the type of *limit*, and `<` its operator.

The following is informative:
+ The only assumption is that a stopwatch that runs eventually passes any limit less than `TimeSpan.MaxValue`. Since the initial value of `lc_<<k>>` is not known, nothing else can be proved from it: neither the elapsed time after the loop, nor anything about another loop or another stopwatch.
+ The limit `TimeSpan.MaxValue` stands for no limit, and is reported as an error. A method that takes the limit as a parameter can have the precondition `maxWait < TimeSpan.MaxValue`. `Timeout.InfiniteTimeSpan` is a negative duration, and is always reached.
+ Dafny proves the rest: it reports an error if the loop goes on after the limit is reached.
+ The second form of the clause is needed because Dafny checks that the value decreases at the end of every iteration, including the last one, when the limit is reached and `lc_<<k>>` doesn't change.
+ The rule says nothing of the calls in the body: a call that never returns, such as `Thread.Sleep(Timeout.InfiniteTimeSpan)`, is not reported.
+ The `decreases` clause replaces the one that Dafny would guess, also for a loop that ends for another reason, such as `while (i < 3 && !watch.IsTimedOut(limit))`.
+ The other properties, such as `ElapsedMilliseconds`, and a stopwatch in a field are not supported by this rule.

Counterparts (see the [Token Mapping](#token-mapping) section):
+ The tokens of the declaration and of the `decreases` clause have the `while`, `do` or `for` keyword as their counterpart, except *condition*, so that an error on the termination of the loop is reported on the keyword.
+ The tokens of the `assert` statement have the limit as their counterpart.
+ The other tokens have the check as their counterpart.

#### Lock Statement

```text
lock (<<expression>>) <<body>>
```

The type of *expression* must be a class or an interface, or `System.Threading.Lock`. The translation result follows the statements that C# generates for a `lock` statement:

```text
var <<temporary>>: <<type>> := <<expression>>;
<<enter>>
```

The declaration of the temporary variable is followed by *enter*, then by the translation of the `try` statement `try <<body>> finally { <<exit>> }` (see the [Try Statement](#try-statement) section). Here *temporary* is a temporary variable (see the [Temporary Variables](#temporary-variables) section), and *type* is the type of *expression*, translated without `?`. *enter* and *exit* are calls of methods declared in the [CAWD framework](#cawd-framework), with *temporary* as their argument, or as their receiver for `System.Threading.Lock`, translated as specified in the [Static Methods](#static-methods) and [Call](#call) sections:
+ For a `System.Threading.Lock`, the instance methods `Enter()` and `Exit()` of `System.Threading.Lock`.
+ Otherwise, the static methods `System.Threading.Monitor.Enter(object)` and `System.Threading.Monitor.Exit(object)`. The conversion of *temporary* to `object` is supported for this call only.

A `lock` statement is numbered as a `try` statement.

The following is informative:
+ Dafny reports an error if it cannot prove that *expression* is not `null`, where C# throws `ArgumentNullException`.
+ The translated code is never executed, so it doesn't matter that the lock is not acquired. What matters for the verification is that `Enter` and `Exit`, as any method, have a frame clause that allows them to modify any object (see the [Frame](#frame) section). After each of them, Dafny forgets what it knew about the fields of objects, as if other threads had run, which they can do before the lock is acquired and after it is released. What Dafny knew about local variables is kept, since other threads cannot modify them. As a consequence, a field tested before the `lock` statement and used in *body*, which is a race condition, is not known to have kept its value in *body*.
+ In *body*, Dafny reasons as if nothing else modified the state, which holds for the data that all threads access only under the same lock. A call in *body*, such as `Monitor.Wait`, which releases the lock while it waits, can modify any object, as any call.
+ The verification doesn't detect deadlocks, nor accesses to shared data that some code makes without the lock (see the [Shared State Between Threads](#shared-state-between-threads) section).

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result that have no other counterpart have the `lock` keyword as their counterpart.

#### Local Function Statement

```text
<<modifiers>> <<returnType>> <<name>><<typeParameters>>(<<parameters>>) <<constraints>> <<body>>
```

*modifiers*: `static` is supported. Other modifiers, such as `async` or `unsafe`, are not supported. Attributes follow the [Attributes](#attributes) section. *body* is a block or an expression body, converted as for a method (see the [Method](#method) section).

A local function is translated to a method of the trait of the class, or of the datatype of the structure, that contains the member where it is declared, as specified in the [Method](#method) section, with the following differences:
+ Its name is the hash of the local function, with the `m_` prefix (see the [Identifiers](#identifiers) section).
+ It is a static method if it has the `static` modifier, if the containing member is static, or if it doesn't use `this`.
+ Its type parameters are those of the containing method, if it is generic, then those of the local functions that contain it, from the outermost, followed by its own.
+ Its parameters are its own, followed by one parameter for each captured variable, as specified below.
+ It has no contract tags, since a local function has no documentation comment, but its nullable analysis attributes give clauses (see the [Nullable Analysis Attributes](#nullable-analysis-attributes) section). Whether it can throw is decided as for a method that is its own root method (see the [Throwing Methods](#throwing-methods) section).

A local function can use the following variables of the containing member, or of a containing local function, which it captures:
+ Parameters.
+ Local variables that are initialized in their declaration and that are not the target of an assignment, an increment or a decrement anywhere in the containing member, as for lambdas (see the [Lambda Expression](#lambda-expression) section).

A local function with the `static` modifier captures nothing. A local function that uses any other variable of the containing member, or that assigns a captured variable, is not supported. The captured variables of a local function also include those of the local functions it calls, so that it can pass them on.

Each captured variable gives a parameter, in the order of declaration of the variables in the containing member. The parameter has the same hash as the variable, so that the body of the local function uses it unchanged, and the type of the variable, or `BoundedSeq<<<elementType>>>` for a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section). A captured parameter of a primary constructor gives no parameter: it is a field of `this`, which the local function uses implicitly (see the [Primary Constructors](#primary-constructors) section).

A call of a local function, `<<name>><<typeArguments>>(<<arguments>>)`, is translated as a call of the method (see the [Call](#call) and [Static Methods](#static-methods) sections), with the type parameters of the containing method and of the local functions that contain it, followed by *typeArguments*, and with the captured variables added after *arguments*, as the hashes of the variables. A local function converted to a delegate, as a method group, is not supported.

Counterparts (see the [Token Mapping](#token-mapping) section): as for a method, with the local function name in place of the method name. The added parameters and arguments have the local function name as their counterpart.

### Calls and Creations

Dafny allows a call or a creation only as a statement on its own, or as the whole right side of an assignment or of a local variable declaration. In the translation, these are the direct positions:
+ The *value* of a local variable declarator.
+ The *value* of an assignment with `=`, not a compound assignment.
+ The *value* of a `return` statement, which is translated to an assignment of `result`, in a method that cannot throw.
+ An expression statement that is only a call or a creation.
+ The *exception* of a `throw` statement, which is evaluated into a temporary variable (see the [Throw Statement](#throw-statement) section).

A call or a creation in a direct position is translated in place, as specified in this section. Anywhere else, including in the receiver or the arguments of another call, it is hoisted (see the [Call Hoisting](#call-hoisting) section). A call of a framework function is an exception: it is an expression, translated in place wherever it is (see the [Framework Function Call](#framework-function-call) section). A call of a method that can throw is another exception: it is always hoisted, even in a direct position (see the [Calls of Throwing Methods](#calls-of-throwing-methods) section). So is a call with `out` or `ref` arguments (see the [Calls With Out and Ref Arguments](#calls-with-out-and-ref-arguments) section).

#### Call

```text
<<receiver>>.<<name>><<typeArguments>>(<<arguments>>)
```

```text
<<name>><<typeArguments>>(<<arguments>>)
```

Translation results:

```text
<<receiver>>.<<#name>><<typeArguments>>(<<arguments>>)
```

```text
<<#name>><<typeArguments>>(<<arguments>>)
```

The called method is obtained from the semantic model. It must be a method of a class or an interface, and is a dependency (see the [Translate](#translate-method) method). This section applies to instance methods. A call of a static method, including an extension method, is translated as specified in the [Static Methods](#static-methods) and [Extension Methods](#extension-methods) sections.

*typeArguments*: in C#, the type arguments of a generic method can be written or inferred. In both cases, they are obtained from the semantic model (`IMethodSymbol.TypeArguments`), and always written in the translation: `<`, followed by each type argument translated as specified in the [Types](#types) section, separated by `, `, and by `>`. If the method is not generic, *typeArguments* is empty. Counterparts: if the type arguments are written in C#, each translated type argument has the C# type argument as its counterpart; otherwise, the tokens of *typeArguments* have the method name as their counterpart.

*receiver*: an expression of a class, interface or type parameter type, including `this`, or `base`. *receiver* can also have an integer type or `char`, if the called method is a member of `System.Int32`, `System.Char` or another structure of these types that the framework declares as a member of the Dafny type of the receiver, such as `ToString(System.IFormatProvider)` for `int`: the framework declares these types as newtypes, which can have members. A call with the null-conditional operator `?.` is translated as specified in the [Null-Conditional Operators](#null-conditional-operators) section.

If the type of *receiver* is a type parameter, Dafny doesn't allow its members to be accessed directly, even with a bound that declares the method (see the [Type Parameters](#type-parameters) section). *receiver* is then translated to:

```text
(<<receiver>> as <<containingType>>)
```

Here *containingType* is the type that contains the called method, as given by the semantic model, translated as specified in the [Types](#types) section, without a `?`. It must be one of the bounds of the type parameter. The parentheses, `as` and *containingType* have *receiver* as their counterpart.

If *receiver* is a constant of an integer type or of `char`, such as `3` in `3.CompareTo(x)`, Dafny would read the constant and the following `.` as a decimal number, and couldn't infer the type of the constant. *receiver* is then translated to:

```text
(<<receiver>> as <<type>>)
```

Here *type* is the newtype of the type of the constant, such as `int32` (see the [Types](#types) section). The parentheses, `as` and *type* have *receiver* as their counterpart.

A call with `base` as *receiver* is translated without the receiver:
+ If the called method is `virtual`, `override` or `sealed override`, the call targets its implementation method, and `<<#name>>` is replaced by the hash of the full documentation comment ID of the called method, with the `b_` prefix (see the [Virtual and Overriding Methods](#virtual-and-overriding-methods) section). The implementation method belongs to the trait of a base class, which the trait of the calling class inherits.
+ Otherwise, the called method cannot be overridden, and the call is translated as if *receiver* were `this`.

In both cases, the `base` keyword and the following `.` have no Dafny counterpart.

*name*: the hash of the signature of the called method, with the `m_` prefix.

*arguments*: each argument is an expression, and arguments are separated by `, `. Arguments with `ref`, `out` or `in` are translated as specified in the [Reference Parameters](#reference-parameters) section. The following forms are also supported:
+ Named arguments. The arguments are written in the order of the parameters. C# evaluates them in the order of the source: if an argument is written before an argument of an earlier parameter, the arguments, from the first one written out of order, are hoisted into temporary variables in the order of the source (see the [Call Hoisting](#call-hoisting) section), then passed in the order of the parameters.
+ Omitted optional arguments. Each omitted argument is replaced by the value that C# passes, as given by the semantic model: the `IArgumentOperation` of the parameter, whose `ArgumentKind` is `DefaultValue`, and whose value is a constant, translated as specified in the [Constants](#constants) section. This value is the default value declared by the method that the call binds to, which matters when an overriding method declares a different default value, or, for a parameter with a caller information attribute, `CallerMemberName`, `CallerLineNumber`, `CallerFilePath` or `CallerArgumentExpression`, the name, line number or file path of the call, or the source text of the argument that the attribute names. The parameters that carry these attributes are ordinary parameters in the declaration (see the [Attributes](#attributes) section). A default value given by `default` or `new <<structure>>()` is the default value of the type (see the [Fields](#fields) section).
+ Arguments for a `params` array parameter given separately, as in `M(1, 2, 3)`. They are translated to an array creation, `new <<elementType>>[<<count>>][<<arguments>>]`, hoisted as any creation (see the [Array Creation](#array-creation) section). An array passed directly is translated as an ordinary argument. For a `params ReadOnlySpan<T>` parameter, they are translated to a span over a sequence, as specified in the [Span Creation](#span-creation) section.

The tokens added for omitted arguments and for the creation of a `params` array have the call as their counterpart.

The following is informative. As for loops (see the [While Statement](#while-statement) section), the translation of a method has no `decreases` clause, and Dafny reports an error if it cannot prove that a recursive call terminates. If the type of *receiver* can be `null` (see the [Types](#types) section), Dafny reports an error if it cannot prove that *receiver* is not `null` at the call. Like overflows, these errors are reported by the verification, and the translation itself succeeds.

#### Framework Function Call

A framework function is a method of a class or an interface declared in the [CAWD framework](#cawd-framework), that the framework manifest lists as a Dafny function. A framework function can be static, such as `string.Concat`.

A call of an instance framework function has the same patterns and translation results as in the [Call](#call) section, with the same rules for *receiver*, *name*, *typeArguments* and *arguments*. A call of a static framework function has the patterns and translation result of the [Static Methods](#static-methods) section, where `<<#type>>` has the `i_` prefix if the type that declares the function is an interface.

A call of a framework function is an expression: it is translated in place wherever it is, and is not hoisted, including in the receiver or the arguments of another call. A framework function can read fields, however, so its calls follow the rule for field accesses in the [Order of Evaluation](#order-of-evaluation) section. Calls of framework functions and of pure methods (see the [Pure Methods](#pure-methods) section) are the only calls supported in contracts (see the [Conditions](#conditions) section).

The following is informative. The preconditions of a framework function are checked by Dafny at each call, as for a method. Since the call is not hoisted, an error on a precondition is reported on the call, even in a condition of a contract.

#### Creation

```text
new <<type>>(<<arguments>>)
```

Translation result:

```text
new <<#name>><<typeArguments>>.<<#constructorName>>(<<arguments>>)
```

The created type is obtained from the semantic model, so that target-typed `new()` is supported. It must be a class, and is a dependency (see the [Translate](#translate-method) method). An array creation is translated as specified in the [Array Creation](#array-creation) section, and follows the same rules on hoisting as other creations. `<<#name>>` is the hash of the class with the `c_` prefix. *typeArguments* contains the type arguments of the created type, translated as specified in the [Types](#types) section, and is empty if the class is not generic. Its tokens have the C# *type* as their counterpart, or the `new` keyword for a target-typed `new()`.

The called constructor is obtained from the semantic model, and `<<#constructorName>>` is its hash with the `n_` prefix (see the [Constructors](#constructors) section). If the class has no constructor, this is the implicit parameterless constructor.

A constructor that the framework manifest lists as a framework function, such as `#ctor(System.Char,System.Int32)` of `System.String`, whose instances have no identity that the translated code can observe, is a static function of the trait of its type. The creation is then translated as a call of a static framework function, in place and not hoisted (see the [Framework Function Call](#framework-function-call) section):

```text
<<#type>>.<<#constructorName>>(<<arguments>>)
```

Here `<<#type>>` is the hash of the type with the `t_` prefix.

*arguments*: translated as the arguments of a call (see the [Call](#call) section).

A creation with an object or collection initializer is translated as specified in the [Object and Collection Initializers](#object-and-collection-initializers) section.

Counterparts (see the [Token Mapping](#token-mapping) section): `<<#name>>`, `.` and `<<#constructorName>>` have the C# *type* as their counterpart, or the `new` keyword for a target-typed `new()`.

#### Object and Collection Initializers

```text
new <<type>>(<<arguments>>) { <<member1>> = <<value1>>, ..., <<memberN>> = <<valueN>> }
```

```text
new <<type>>(<<arguments>>) { <<element1>>, ..., <<elementN>> }
```

The first pattern is an object initializer, and the second a collection initializer. The parentheses can be omitted when there is no argument, and *type* when the creation is target-typed. A creation with an initializer is always hoisted, even in a direct position: the object is created into a temporary variable, the initializer is applied to it, and the creation is replaced by the temporary variable, as in C#, where the target of `var x = new Foo { A = 1 };` is assigned only after the initializer.

In an object initializer, each *member* is a field or a property of the created class, assigned in order. A nested initializer, as in `{ Address = { City = "Paris" } }`, and an index initializer, as in `{ ["key"] = 1 }`, are not supported.
+ A member that is a field that is not `readonly`, or a property with a `set` accessor, is assigned after the creation, with the statement `<<temporary>>.<<member>> = <<value>>;`, translated as specified in the [Expression Statement](#expression-statement) section. So is a property with an `init` accessor of a class that is not translated, which is an external, generated or unverified type: the statement is a call of its accessor, and the class has no initializer constructor.
+ A member that is an auto-property with an `init` accessor of a translated class, whose backing field is a `const` field (see the [Auto-Properties](#auto-properties) section), cannot be assigned after the creation in Dafny. Its value is given to an initializer constructor, as specified below. Its *value* is evaluated before the constructor runs, rather than after as in C#. A *value* that contains a call is therefore supported only if the constructor has no effect that the call could observe: the class derives from `object`, the constructor is implicit, or its body only assigns fields and auto-properties of `this` with values that contain no call or creation and its constructor initializer contains none, no initializer of a field or an auto-property of the class contains a call or a creation, and no argument of the creation contains a call. All the *values* of the `init` members are then evaluated into temporary variables before the creation, in the order of the source, and passed to the initializer constructor in its order. A property with an `init` accessor that has a body is not supported, except a normalizing `init` accessor, whose property is an auto-property (see the [Properties](#properties) section).

A member with the `required` modifier is a field or an auto-property of the class or of a base class. C# checks that each creation assigns it in its object initializer, unless the called constructor has the `System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute` attribute. A `required` member whose type has no default value (see the [Fields](#fields) section), such as a reference type that cannot be `null`, is given to an initializer constructor as an `init` auto-property is, whether it has an `init` accessor, a `set` accessor, or is a field, and with the same rule on its value. It doesn't need to be assigned by the constructor chain, since every creation gives its value. A `required` member that is a property with accessors that have a body is not supported. A constructor with the `SetsRequiredMembers` attribute follows the usual rules, and must assign the member itself. The Dafny constructor of a C# constructor without this attribute is not written if the class has `required` members without default value, since no creation can use it.

If the object initializer assigns `init` auto-properties, or `required` members without default value, the creation uses an initializer constructor instead of the Dafny constructor of the C# constructor. The class gets an initializer constructor for each combination of a C# constructor and a set of such members that the creations of the compilation use. It is translated as the Dafny constructor of the C# constructor (see the [Constructors](#constructors) section), with these differences:
+ Its name is the hash, with the `n_` prefix, of the documentation comment ID of the C# constructor, followed by `/init/` and the names of the members, in the order of their declaration, from the base classes to the created class, separated by `,`, such as `M:My.Namespace.Person.#ctor/init/Name,Age`.
+ Its parameters are the parameters of the C# constructor, followed by one parameter for each member, whose hash is based on the name of the constructor, followed by `/` and the name of the member, with the `p_` prefix.
+ In the first phase, the field of each member, or its backing field for an auto-property, is assigned from its parameter. If the field also has an initializer or a phase one assignment in the constructor chain, that value is evaluated, with `var _ := <<value>>;`, but not assigned, since a `const` field is assigned only once.
+ After the clauses of the preconditions of the C# constructor, it gets the `requires` clauses of the preconditions of the accessors of its members (see the [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) section). Its other clauses are those of the Dafny constructor (see the [Contracts of Constructors](#contracts-of-constructors) section).

The translation result of the creation is then `new <<#class>><<typeArguments>>.<<#initializerConstructor>>(<<arguments>>, <<value1>>, ..., <<valueM>>)`, with the values of the `init` auto-properties in the order of their declaration, followed by the assignments of the other members. The values are hoisted as for any argument.

An object initializer of a readonly structure creation assigns fields and auto-properties of the structure, whose backing fields are then used. The structure is created into a temporary variable, as for a class, and the creation is translated to the datatype update `<<temporary>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>)`, as for a `with` expression (see the [Structure With Expression](#structure-with-expression) section). A collection initializer of a structure is not supported.

In a collection initializer, each *element* is an expression, or a list `{ <<argument1>>, ..., <<argumentK>> }`, as for a dictionary. For each element, in order, the `Add` method that C# calls, as given by the semantic model, is called on the temporary variable, with the element or the arguments of the list as arguments. The call is translated as an expression statement (see the [Expression Statement](#expression-statement) section), and follows the rules of calls, including those of the [Calls of Throwing Methods](#calls-of-throwing-methods) section. The created type is usually a collection declared in the framework, such as `List<T>`.

A collection expression `[<<element1>>, ..., <<elementN>>]` whose type is a class, as given by the semantic model, is translated as `new <<type>>() { <<element1>>, ..., <<elementN>> }`, if the class has a parameterless constructor and an `Add` method, as `List<T>` does. A spread element, `..<<source>>`, is translated as specified in the [Spread Elements](#spread-elements) section. A collection expression whose type is an array is translated as specified in the [Array Creation](#array-creation) section, a collection expression whose type is a framework collection that is a readonly structure, such as `ImmutableArray<T>`, as specified in the [Spread Elements](#spread-elements) section, and other collection expressions, such as those of an interface type, are not supported.

A collection expression with a `with` element of C# 15, such as `[with(capacity: 4), 1]` or `[with(StringComparer.Ordinal), "a"]`, is not supported (`UnsupportedCollectionExpression`), at the location of the `with` element. Its arguments are passed to the constructor or the builder method of the collection, and can change its behavior, as a comparer does.

The following is informative. C# runs the constructor first, then assigns the `init` auto-properties. With an initializer constructor, the bodies of the constructors of the chain see the final values of these properties instead of the values they had before. The difference is visible only if a constructor body reads such a property, which is of little use, since the object initializer replaces the value.

Counterparts (see the [Token Mapping](#token-mapping) section): the declaration of the temporary variable has the creation as its counterpart. Each assignment and each call of `Add` has its member or its element as its counterpart, and each added argument of an initializer constructor has its member. The tokens of an initializer constructor have the class name as their counterpart.

### Call Hoisting

A call or a creation that is not in a direct position (see the [Calls and Creations](#calls-and-creations) section) is hoisted: it is evaluated into a temporary variable, declared before the statement that contains it, and replaced by that variable.

#### Temporary Variables

A hoisted call or creation gives the statement:

```text
var <<temporary>>: <<type>> := <<call>>;
```

*temporary* is `h_` followed by a decimal number, starting at 1 for each method or constructor and incremented for each temporary variable, so that the names of temporary variables are unique in the method. They are not hashed and not stored in `IdentifiersHashTable`. They cannot clash with hashed identifiers, since no hash has the `h_` prefix.

*type* is the type of the call or creation, as given by the semantic model, translated as specified in the [Types](#types) section.

*call* is the call or creation, translated in place as specified in the [Calls and Creations](#calls-and-creations) section. Its own receiver and arguments can contain hoisted calls and creations, which are hoisted before it.

#### Order of Evaluation

The statements of temporary variables are written immediately before the translation of the statement that contains the hoisted expressions, in the same block, and in the order in which C# evaluates the expressions: from left to right, the receiver of a call before its arguments, and the arguments of a call before the call itself.

The other parts of an expression are evaluated after the hoisted calls. This doesn't change their value as long as a call cannot modify them: a call cannot modify a local variable or a parameter, but it can modify a field. For this reason, when a statement contains a hoisted call or creation, every field access, every read of a pure getter and every call of a framework function of the statement is hoisted too, in the same order of evaluation, with the statement:

```text
var <<temporary>>: <<type>> := <<fieldAccess>>;
```

Here *type* is the type of the field, the property or the call, as described below for type parameters, and *fieldAccess* is translated as specified in the [Field Access](#field-access), [Property Access](#property-access) or [Framework Function Call](#framework-function-call) section.

If *type* is a type parameter `T`, C# can give it the annotation `T?`, since the value can be the default value of `T`, even where the code only declares `T`. The type of a temporary variable is then `T` if the declaration that gives the value has the type `T` without annotation: the field, the property or the indexer, the return type of the called method, the element type of the array, or the result type of the awaited task. The annotation is only removed, never added: a value declared with the type `T?` still has an unsupported type (see the [Nullable Type Parameters](#nullable-type-parameters) section). The declared type is also the one that decides whether a value can be `null`, so that a comparison with `null` of a value declared with the type `T` is not supported (`NullComparison`), as for a parameter.

An `else if` is translated as an `else` part that contains only an `if` statement (see the [If Statement](#if-statement) section). The statements of temporary variables of its condition are therefore written in the `else` part, and are evaluated only when the first condition is false, as in C#.

#### Conditional Evaluation

In C#, the right operand of `&&`, `||`, `??` and the C#V `implies` operator (see the [C#V Extensions](#cv-extensions) section) and the branches of `?:` are evaluated only under a condition. If such an operand or branch contains a hoisted call or creation, a hoisted `is` or `switch` expression (see the [Is Pattern Expression](#is-pattern-expression) and [Switch Expression](#switch-expression) sections), a read that is hoisted because the statement contains a hoisted call or creation (see the [Order of Evaluation](#order-of-evaluation) section), or is a throw expression (see the [Throw Expression](#throw-expression) section), the whole operator expression is hoisted into a temporary variable, with the following translation results, and replaced by that variable. The hoisted statements of the left operand or of the condition are written before these statements, and those of the right operand or of a branch inside the corresponding block.

The temporary variable has the type of the expression. If C# gives it the type `T?`, where `T` is a type parameter, the type is `T` if the declared type of each branch other than a throw expression, as described in the [Order of Evaluation](#order-of-evaluation) section, is `T` without annotation. The same rule applies to a hoisted `switch` expression.

For `<<left>> && <<right>>`:

```text
var <<temporary>>: bool := <<left>>;
if <<temporary>>
{
    <<temporary>> := <<right>>;
}
```

For `<<left>> || <<right>>`:

```text
var <<temporary>>: bool := <<left>>;
if !<<temporary>>
{
    <<temporary>> := <<right>>;
}
```

For `<<left>> implies <<right>>`, which is `!<<left>> || <<right>>`:

```text
var <<temporary>>: bool := !(<<left>>);
if !<<temporary>>
{
    <<temporary>> := <<right>>;
}
```

For `<<condition>> ? <<whenTrue>> : <<whenFalse>>`:

```text
var <<temporary>>: <<type>>;
if <<condition>>
{
    <<temporary>> := <<whenTrue>>;
}
else
{
    <<temporary>> := <<whenFalse>>;
}
```

For `<<left>> ?? <<right>>`, when the type of *left* can be `null` (see the [Null-Coalescing Operator](#null-coalescing-operator) section):

```text
var <<temporary>>: <<type>>;
if <<left>> != null
{
    <<temporary>> := <<left>>;
}
else
{
    <<temporary>> := <<right>>;
}
```

Here *type* is the type of the conditional or null-coalescing expression, as given by the semantic model. *left* is written twice, which is equivalent to evaluating it once, since its calls and creations are hoisted before these statements. `&`, `|` and `^` on `bool` evaluate both operands, so they need no special translation.

When a branch or the right operand is a throw expression, the assignment `<<temporary>> := ...;` of its block is replaced by the translation of the statement `throw <<exception>>;` (see the [Throw Statement](#throw-statement) section). `<<temporary>>` is then not assigned on that path. Dafny accepts this, since the path ends with `return`, `break` or `assert false;`.

#### Loop Conditions

The condition of a `while` statement, and of the `while` statement that translates a `for` statement, is evaluated before each iteration. If it contains hoisted calls or creations, the statements of its temporary variables are written before the loop, and again at the end of the loop body, after the incrementors of a `for` statement. In the second copy, the declarations `var <<temporary>>: <<type>> := <<value>>;` become assignments `<<temporary>> := <<value>>;`, and the declarations `var <<temporary>>: <<type>>;` are removed. This doesn't apply to the temporary variables declared in a nested block, such as that of the right operand of `&&`: each copy of the block declares its own.

The loop body must not contain a `continue` statement that applies to the loop, since it would skip the evaluation of the condition.

The following is informative. Dafny can rarely guess a `decreases` clause for a condition that depends on a temporary variable, so such a loop is usually reported as an error on termination, unless postconditions of the called methods give enough information, or the condition compares the time of a stopwatch with a limit (see the [Loops With a Time Limit](#loops-with-a-time-limit) section).

Counterparts (see the [Token Mapping](#token-mapping) section):
+ In the statement of a temporary variable, `var`, *temporary*, `:`, *type*, `:=` and `;` have the hoisted call, creation or field access as their counterpart.
+ Each use of a temporary variable has the hoisted expression as its counterpart.
+ The tokens of the conditional evaluation translation results outside entities have the whole operator expression as their counterpart.

### Asynchronous Code

Asynchronous code is translated as synchronous code. The task types are `System.Threading.Tasks.Task`, `Task<TResult>`, `ValueTask` and `ValueTask<TResult>`. The result type of a method whose return type is a task type is the type argument of `Task<TResult>` or `ValueTask<TResult>`, and the method has no result type for `Task` and `ValueTask`, as a method that returns `void`. The result type of another method is its return type.

#### Task Results

A method whose return type is a task type is translated with its result type as return type, everywhere its return type is used: in its declaration, in the `Outcome` of a method that can throw (see the [Outcome Type](#outcome-type) section), in the declarations of the methods that override or implement it, and in the binding of its contracts, where the return value has the result type. This applies to the methods of the compilation, to the methods declared in the framework or in an external type, and to generated and unverified members. A task type in any other position, such as the type of a parameter, of a field, of a property, of a local variable other than a task variable (see the [Task Variables](#task-variables) section), a type argument such as in `Func<Task>`, or an array element, is not supported (`AsynchronousCode`): a framework, external or generated member whose declaration uses it is not declared, as for a type that is not resolved.

The `async` modifier of a method or of a local function is ignored, except on a method or a local function that returns `void`, which is not supported (`AsynchronousCode`): its exceptions are not observable by its caller. An `async` lambda, an asynchronous iterator and `await foreach` are not supported (`AsynchronousCode`).

In the body of an `async` method, `return <<expression>>;` returns *expression*, whose type is the result type, and `return;` ends a method without result type, as in C#. In the body of a method that returns a task type and is not `async`, the returned expression must be a task expression (see the [Task Expressions](#task-expressions) section): `return <<task>>;` is translated as `return await <<task>>;` would be in an `async` method. An expression body is converted as for any method (see the [Method](#method) section).

#### Task Expressions

A task expression is an expression whose type is a task type, of one of the following forms. Another expression whose type is a task type, wherever it is written, is not supported (`AsynchronousCode`).
+ The call of a method whose return type is a task type, other than the methods of the task types and of `System.Threading.Tasks.Task`. It is translated as a call (see the [Call](#call) section), whose value has the result type of the method.
+ `Task.FromResult(<<value>>)` and `ValueTask.FromResult(<<value>>)`, whose value is *value*, and `Task.CompletedTask` and `ValueTask.CompletedTask`, which have no value.
+ A task variable (see the [Task Variables](#task-variables) section).
+ `<<task>>.ConfigureAwait(<<argument>>)`, where *task* is a task expression: the call is dropped, and the expression is translated as *task*. *argument* must have no hoisted part (see the [Call Hoisting](#call-hoisting) section), and is not translated.

#### Await Expression

```text
await <<task>>
```

*task* must be a task expression, or one of the forms below. The value of the `await` expression, if *task* has a value, is the value of *task*, and it is hoisted as a call is (see the [Call Hoisting](#call-hoisting) section): `await M(x)` is the call `M(x)`, with all its contracts. For a task variable, the `await` expression is the second step of the task (see the [Task Variables](#task-variables) section).

The following forms are also supported:
+ `await Task.Delay(<<arguments>>)` and `await Task.Yield()` are translated as `Interleave();`, a method of the [CAWD framework](#cawd-framework) without parameters, without body contracts, with the frame clause of all methods (see the [Frame](#frame) section): after it, Dafny forgets what it knew about the fields of objects, since other code can run while the method waits. The arguments of `Task.Delay` must have no hoisted part. If the contract of the method in the catalog has preconditions, each of them that can be translated gives the statement `assert <<condition>>;` before the call of `Interleave`, with its parameters replaced by the translated arguments, and with the argument as its counterpart. The arguments are not translated otherwise. These forms have no value. The awaited task can be followed by `.ConfigureAwait(<<argument>>)`, with the rule given above for task expressions, as in `await Task.Delay(1).ConfigureAwait(false)`.
+ `await Task.WhenAll(<<task1>>, ..., <<taskN>>)`, used as an expression statement, where each task is a task variable or the call of a method, as in the first form of task expressions: the calls are translated first, each as the first step of a task variable (see the [Task Variables](#task-variables) section), in order, then the tasks are awaited in order, as with `await`. The result of `Task.WhenAll` is not used. The call can be followed by `.ConfigureAwait(<<argument>>)`, as for `Task.Delay`.

#### Task Variables

A task variable is a local variable whose type is a task type, whose initializer is the call of a method whose return type is a task type, other than the methods of the task types and of `System.Threading.Tasks.Task`. It is never assigned after its declaration, and it is used only as a task expression, in the body that declares it and not in one of its local functions. The task of the call runs in two steps, since C# runs the called method synchronously up to its first `await` of an incomplete task, at the call, and completes it at some point before the `await` of the task variable returns:
+ **The creation**, the declaration of the variable: the method is called, and its result is stored, together with its exception, if it throws, then the frame changes:

  ```text
  var <<#name>>: <<type>> := <<call>>;
  Interleave();
  ```

  *type* is the return type of the call: its result type, or `Outcome<<<resultType>>>` if the method can throw, with `()` for a method without result type. A method that cannot throw and has no result type gives `<<call>>;` without variable. The call is not followed by the test of a thrown exception (see the [Calls of Throwing Methods](#calls-of-throwing-methods) section): its exception is thrown at the `await`. `Interleave()` is the method of the framework described in the [Await Expression](#await-expression) section.
+ **The await**, each `await` of the task variable:

  ```text
  Interleave();
  ```

  followed, if the method can throw, by `if <<#name>>.Thrown? { <<exit>> }`, where *exit* is the exception exit of `<<#name>>.exception` (see the [Exception Exits](#exception-exits) section). The value of the `await` expression is `<<#name>>.value` if the method can throw and has a result type, `<<#name>>` if it cannot throw and has a result type, and nothing otherwise.

A task variable that is never awaited is a task whose completion the method doesn't observe: only its creation is translated. `return <<#name>>;` in a method that is not `async` is translated as `return await <<#name>>;`.

The following is informative:
+ The postconditions of the called method are known after the call, in the creation step, and Dafny forgets what they say about the fields of objects at the `Interleave()` that follows. What they say about the result alone, such as `result > 0` for an `int` result, still holds at the `await`. Code between the creation and the `await` cannot rely on the effects of the method, in either direction: it can run before them, or after them, and code that depends on them is incorrect, which the verification reports when this dependency is needed for a proof.
+ C# throws the exceptions of an `async` method at the `await`, including those of its synchronous part. A method that returns a task and is not `async`, such as an external method that checks its arguments, throws at the call. The translation throws at the `await` in both cases: the code between the call and the `await` is then verified on executions that C# doesn't run, which can report an error that doesn't exist, but doesn't miss one, since the state at the `await` is unknown anyway.
+ A task stored in a field, in a collection or passed as an argument, `Task.WhenAny`, `.Result`, `.Wait()`, `ContinueWith` and `Task.Run` are not supported, as any other expression of a task type.

#### Await Using

```text
await using (<<resource>>) <<body>>
```

```text
await using <<declaration>>;
```

An `await using` statement or declaration is translated as a `using` statement (see the [Using Statement](#using-statement) section), whose resource must be a class or an interface that implements `System.IAsyncDisposable` rather than `System.IDisposable` (`UnsupportedResource` otherwise), and whose *disposal* is the call of its `DisposeAsync` method, awaited: the call itself, as for `await <<resource>>.DisposeAsync()`. `System.IAsyncDisposable` is resolved as any type, in the framework or as an external type (see the [Referenced Assemblies](#referenced-assemblies) section).

The following is informative:
+ Dafny verifies sequential code, and assumes that nothing else modifies the state of the program between two statements of a method. At each `await`, other code can run, and modify any object that the method uses. The translation of an `await` is a call, or `Interleave()`, whose frame clause allows the modification of any object: Dafny forgets what it knew about the fields of objects, as after any call (see the [Frame](#frame) section). Local variables cannot be modified by other code, and keep their values.
+ An `async` method whose awaited tasks are all complete runs synchronously, and that is the execution that the translation verifies. What remains is true parallelism, which the translation leaves to the developer, as for threads (see the [Lock Statement](#lock-statement) and [Shared State Between Threads](#shared-state-between-threads) sections).
+ `Task` is never declared as a type, so that the members of `Task<TResult>`, which hide those of `Task` with other return types, such as `ConfigureAwait`, don't give Dafny declarations with the same name.

Counterparts (see the [Token Mapping](#token-mapping) section): `Interleave();`, the test of the exception of a task variable and the tokens of the second step have the `await` expression as their counterpart, and the tokens of the creation that have no other counterpart have the declarator of the task variable.

### Expressions

An expression that has a constant value is always translated as specified in the [Constants](#constants) section, whatever its kind. Any other expression is translated according to its kind, as specified in this section. Calls and creations are translated as specified in the [Calls and Creations](#calls-and-creations) and [Call Hoisting](#call-hoisting) sections. Other kinds of expressions are not supported. This excludes, among others, assignments and increments used as values, `/` and `%` on signed integer types (Dafny division rounds differently from C# for negative operands), casts other than those of the [Cast Expression](#cast-expression) section, and the `??=` operator. `typeof` expressions are supported as specified in the [Typeof Expression](#typeof-expression) section, and as the argument of `Enum.IsDefined` (see the [Enums](#enums) section). The `is` operator is supported with the patterns of the [Patterns](#patterns) section, the `as` operator as specified in the [As Operator](#as-operator) section, the `?.` and `?[]` operators as specified in the [Null-Conditional Operators](#null-conditional-operators) section, interpolated strings as specified in the [Interpolated Strings](#interpolated-strings) section, the bitwise and shift operators on integer types as specified in the [Bitwise and Shift Operators](#bitwise-and-shift-operators) section, and `checked` and `unchecked` expressions as specified in the [Checked and Unchecked Expressions](#checked-and-unchecked-expressions) section.

The type of each expression must be supported, as specified in the [Types](#types) section, or be the type of `null`. An implicit conversion must be one of the following, and Dafny performs them without any added syntax:
+ An identity conversion, including a conversion between types that differ only in the names of the elements of their tuple types, at any depth, such as the tuple literal conversion of `(string.Empty, [])`, whose first element is named `Empty`, to `(string Name, int[] Values)`: Dafny tuples have no element names (see the [Tuples](#tuples) section).
+ A conversion from a class or interface to one of its bases, directly or indirectly, that it follows, except from `string` (see the [Strings](#strings) section).
+ A conversion from a type parameter to one of its bounds (see the [Type Parameters](#type-parameters) section).
+ A conversion of `null` to a class, interface or array type.
+ An implicit span conversion, from an array or a `string` to `ReadOnlySpan<T>`, from an array to `Span<T>`, or from `Span<T>` to `ReadOnlySpan<T>`, translated as specified in the [Span Creation](#span-creation) section. Unlike the others, it adds a call of a framework function.
+ A conversion of an `ImmutableArray<T>` to `IReadOnlyList<T>` or `IReadOnlyCollection<T>`, translated as specified in the [Collection Structure Conversions](#collection-structure-conversions) section. It adds a call of a framework method, which is hoisted.

A class or interface follows a base if the computation of root methods follows the base from it (see the [Identifiers](#identifiers) section): the Dafny type of the class or interface then extends that of the base. A type declared in the framework only extends the bases that the framework manifest declares for it, directly or through the declared types, so a value of such a type, or of a class of the compilation that derives from it, doesn't convert to a .NET base that the manifest doesn't declare, such as an external base class (see the [External Types](#external-types) section). The same rule applies wherever the translation relies on the conversion of a type to one of its bases: the `as` operator and the type patterns, in both directions, since Dafny rejects a type test or a cast between types that don't extend one another (see the [As Operator](#as-operator) and [Patterns](#patterns) sections), the iteration variable of a `foreach` statement (see the [Foreach Statement](#foreach-statement) section), and the elements of a spread element (see the [Spread Elements](#spread-elements) section). A conversion that relies on a base that is not followed is not supported (`SymbolWithoutSource`).

An implicit numeric conversion from an integer type or `char` to an integer type is also supported, such as from `int` to `long` or from `byte` to `int`. C# applies these conversions, among others, to the operands of arithmetic and comparison operators, which it defines only on `int`, `uint`, `long`, `ulong`, `nint` and `nuint`: in `c >= 'a'` with a `char` `c`, or in `b1 + b2` with `byte` operands, the operands are converted to `int`. The translation result is:

```text
(<<expression>> as <<type>>)
```

Here *type* is the destination type, translated as specified in the [Types](#types) section. The parentheses, `as` and *type* have *expression* as their counterpart. If the source and destination types have the same Dafny type, such as `int` and `nint` when `NativeIntegerSize` is `Bits32`, the conversion is an identity conversion and nothing is added. A conversion of a constant is not translated this way, since the converted value is itself a constant (see the [Constants](#constants) section).

The following is informative. Dafny checks that the converted value is in the range of *type*, which always holds for an implicit numeric conversion.

In addition, the type arguments of the source and destination types must be identical, including their nullable annotations, at any depth (see the [Types](#types) section). For example, a conversion from `List<Foo>` to `List<Foo?>` is not supported, while a conversion from `Box<int>` to `IBox<int>?` is supported, since only the nullable annotation of the type itself changes.

#### Constants

An expression of type `bool`, of an integer type or of an enum type that has a constant value, as given by the semantic model, is translated to that value: `true`, `false`, or the decimal integer, enclosed in parentheses if it is negative, such as `(-5)`. This applies to literals, whatever their suffix (`L`, `U`, `UL`), to constants such as `int.MaxValue`, and to constant expressions such as `1 + 2` or `unchecked((byte)300)`, whose value is `44`. The parts of the expression are not translated, so that the rule on symbols with no source doesn't apply to them. All tokens of the translation, including the parentheses and `-` of a negative value, have the whole C# expression as their counterpart (see the [Token Mapping](#token-mapping) section).

An expression of type `char` that has a constant value is translated to the decimal value of its UTF-16 code unit, such as `97` for `'a'`.

An expression of type `string` that has a constant value is translated to a call of the `StringLiteral` function declared in the framework (see the [Strings](#strings) section), with the sequence of the UTF-16 code units of the value, in decimal and separated by `, `. For example, `"abc"` is translated to `StringLiteral([97, 98, 99])`, and `""` to `StringLiteral([])`. If the constant value is `null`, such as for a `const string` field initialized with `null`, the expression is translated to `null`. The `string.Empty` field, which is not a constant in C#, is translated as the constant `""`.

These two rules apply to literals, to constants and to constant expressions, as for `bool` and integer types, and so do the rules on the parts of the expression and on counterparts.

`nint.MinValue`, `nint.MaxValue`, `nuint.MinValue` and `nuint.MaxValue` are not constants in C#, since their values depend on the platform. They are translated as constants, with the values for the size given by the `NativeIntegerSize` option (see the [TranslatorOptions Class](#translatoroptions-class)).

The `null` literal is translated to `null`.

#### Names

| C# | Translation result |
| -- | ------------------ |
| A local variable | The hash of the variable, with the `v_` prefix |
| A parameter | The hash of the parameter, with the `p_` prefix |
| `this` | `this` |

#### Field Access

```text
<<receiver>>.<<name>>
```

```text
<<name>>
```

Translation results:

```text
<<receiver>>.<<#name>>
```

```text
<<#name>>
```

The field is obtained from the semantic model. It must be a field of a class, and its class is a dependency (see the [Translate](#translate-method) method). `<<#name>>` is the hash of the field, with the `f_` prefix. The second form, with no receiver, accesses a field of `this`. This section applies to instance fields. A static field is accessed as specified in the [Static Field Access](#static-field-access) section, and the use of a `const` field is a constant (see the [Constants](#constants) section).

*receiver*: an expression of a class or type parameter type, including `this`, or `base`. With `base`, the access is translated as if *receiver* were `this`, since fields are not virtual and are inherited by the trait of the class. An access with the null-conditional operator `?.` is translated as specified in the [Null-Conditional Operators](#null-conditional-operators) section.

If the type of *receiver* is a type parameter, *receiver* is translated as for a call, to `(<<receiver>> as <<containingType>>)`, where *containingType* is the class that declares the field, which must be one of the bounds of the type parameter (see the [Call](#call) section).

The following is informative. If the type of *receiver* can be `null`, Dafny reports an error if it cannot prove that *receiver* is not `null`. When the statement that contains a field access also contains a hoisted call, the field access is hoisted too (see the [Order of Evaluation](#order-of-evaluation) section).

#### Property Access

```text
<<receiver>>.<<name>>
```

```text
<<name>>
```

A property access that is read is a call of the `get` accessor of the property, with no argument. It is translated as specified in the [Call](#call) section, as if it were written `<<receiver>>.get_<<name>>()` or `get_<<name>>()`, with the same rules for *receiver*, including `base` and type parameter types. Like any call, it is translated in place in a direct position, for example in `int count = o.Count;`, and hoisted elsewhere (see the [Call Hoisting](#call-hoisting) section). The `Length` property of an array is an exception, translated as specified in the [Array Length](#array-length) section.

If the `get` accessor is a pure getter (see the [Pure Getters](#pure-getters) section) or a framework function (see the [Framework Function Call](#framework-function-call) section), the read is a function call instead, `<<receiver>>.<<#name>>()` or `<<#name>>()`, which is an expression: it is translated in place wherever it is, and is not hoisted. It reads fields, however, so it follows the rule for field accesses in the [Order of Evaluation](#order-of-evaluation) section.

A property access that is assigned is translated as specified in the [Expression Statement](#expression-statement) section.

The property is obtained from the semantic model, and the class or interface that declares it is a dependency (see the [Translate](#translate-method) method).

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses of the call have the property name as their counterpart.

#### Element Access

```text
<<receiver>>[<<index>>]
```

An element access is a call of the `get` accessor of an indexer, with *index* as its argument. It is supported only if that accessor is a framework function (see the [Framework Function Call](#framework-function-call) section), such as `get_Chars(System.Int32)` for a `string`. An element access that is assigned calls the `set` accessor instead, as specified in the [Expression Statement](#expression-statement) section. An element access on an array is translated as specified in the [Array Element Access](#array-element-access) section. Other element accesses are not supported.

Translation result:

```text
<<receiver>>.<<#name>>(<<index>>)
```

*receiver* and `<<#name>>` are translated as in the [Call](#call) section, and *index* as an argument.

The following is informative. For a `string`, Dafny checks the precondition of `get_Chars`, and reports an error if it cannot prove that *index* is in range. For a `Dictionary<TKey, TValue>`, `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>` or `OrderedDictionary<TKey, TValue>`, Dafny checks the precondition of `get_Item`, and reports an error if it cannot prove that the dictionary contains the key, for which C# throws `KeyNotFoundException`.

Counterparts (see the [Token Mapping](#token-mapping) section): `.` and `<<#name>>` have `[` as their counterpart, `(` has `[` and `)` has `]`.

#### Ranges and Indices From the End

```text
<<receiver>>[^<<k>>]
```

```text
<<receiver>>[<<start>>..<<end>>]
```

*receiver* must be an array, a `string` or a span. An index from the end, `^<<k>>`, and a range, `<<start>>..<<end>>`, are supported only when written directly in the brackets: a variable or an expression of type `System.Index` or `System.Range` is not supported. *start* and *end* can each be omitted, and each can be an index from the end. *k*, *start* and *end* are expressions of type `int`.

If *receiver* is used more than once in the translation result, and is not a local variable, a parameter or a constant, it is first evaluated into a temporary variable (see the [Temporary Variables](#temporary-variables) section), which then replaces it, so that it is evaluated once, before *k*, *start* and *end*, as in C#. In a lambda, a condition of a contract or the expression of a pure method or a pure getter, nothing is hoisted: *receiver* is written each time, which is equivalent, since it is then an expression without effect.

*length* stands for `ArrayLength(<<receiver>>)` for an array (see the [Array Length](#array-length) section), and for the call of the framework function `get_Length` for a string or a span. An index from the end `^<<k>>` is translated to `(<<length>> - <<k>>)`, as an index, as *start* or as *end*. An omitted *start* is `0`, and an omitted *end* is *length*.

An index from the end on an array, a string or a span is then an element access, translated as specified in the [Array Element Access](#array-element-access) or [Element Access](#element-access) section, with `(<<length>> - <<k>>)` as *index*.

A range on a string is a call of the framework function `Substring(System.Int32)`, if *end* is omitted, and `Substring(System.Int32,System.Int32)` otherwise, as C# does:

```text
<<receiver>>.<<#substring>>(<<start>>)
```

```text
<<receiver>>.<<#substring>>(<<start>>, (<<end>> - <<start>>))
```

It is an expression, translated in place, which can be used in a condition of a contract. *start* is written twice in the second form, which is equivalent to evaluating it once, since its calls and creations are hoisted.

A range on a span is a call of the framework function `Slice(System.Int32)`, if *end* is omitted, and `Slice(System.Int32,System.Int32)` otherwise, as C# does, in the same forms as `Substring` for a string. The result is a span over the same memory, not a copy.

A range on an array creates a new array, with the elements of the range, as C# does. The range is first evaluated into a temporary variable of the sequence type `seq<<<elementType>>>`, where *elementType* is the element type of the array, translated as specified in the [Types](#types) section, and the array is created from it as specified in the [Array From Sequence](#array-from-sequence) section:

```text
var <<temporary>>: seq<<<elementType>>> := <<receiver>>[<<start>>..<<end>>];
```

A Dafny slice of an array gives the sequence of its elements, and Dafny checks that `0 <= <<start>> <= <<end>> <= <<length>>`, where C# throws `ArgumentOutOfRangeException`. The creation is hoisted, as any creation (see the [Calls and Creations](#calls-and-creations) section).

The following is informative. For a string, the preconditions of `Substring` give the same checks. The subtraction `<<end>> - <<start>>` can overflow only when these checks fail, so Dafny reports the overflow, if it cannot prove that it doesn't happen, in the same cases as the precondition.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens added for *length*, for an omitted bound, and for the subtraction, have `^` or `..` as their counterpart. The tokens of the call of `Substring` have `[` as their counterpart, and the closing parenthesis has `]`.

#### Parenthesized Expression

```text
(<<expression>>)
```

The translation result is identical, with *expression* translated.

#### Unary Operators

| C# | Operand type | Translation result |
| -- | ------------ | ------------------ |
| `!<<operand>>` | `bool` | `!<<operand>>` |
| `-<<operand>>` | `int`, `long`, `nint` | `-<<operand>>` |
| `+<<operand>>` | `int`, `uint`, `long`, `ulong`, `nint`, `nuint` | `<<operand>>` |
| `-<<operand>>`, `+<<operand>>` | `float`, `double` | See the [Floating Point](#floating-point) section |
| `-<<operand>>`, `+<<operand>>` | `decimal` | See the [Decimal](#decimal) section |

The operand type is the type of the operand after the implicit conversions applied by C#: for example, `-b` with a `byte` `b` converts `b` to `int`, and `-u` with a `uint` `u` converts `u` to `long` (see the [Expressions](#expressions) section).

#### Binary Operators

```text
<<left>> <<operator>> <<right>>
```

Translation result:

```text
(<<left>> <<operator>> <<right>>)
```

The parentheses keep the order of evaluation of C#, since Dafny has different precedence rules and requires parentheses to mix `&&` and `||`.

*operator* is translated as follows, and other operators are not supported:

| C# operator | Operand type | Dafny operator |
| ----------- | ------------ | -------------- |
| `+`, `-`, `*` | An integer type | Same |
| `/`, `%` | An unsigned integer type | Same |
| `<`, `<=`, `>`, `>=` | An integer type | Same |
| `==`, `!=` | An integer type, `bool`, an enum, a class or interface other than `string` and records, an array | Same |
| `&&`, `\|\|` | `bool` | Same |
| `&` | `bool` | `&&` |
| `\|` | `bool` | `\|\|` |
| `^` | `bool` | `!=` |
| `implies` | `bool` | `==>` |

`&` and `|` on `bool` can be translated to their short-circuit equivalents because a translated expression has no side effects. `implies` is the operator of C#V (see the [C#V Extensions](#cv-extensions) section). Like `&&`, it evaluates its right operand only when its left operand is `true`, as `==>` does in Dafny.

The operand type is the type of both operands after the implicit conversions applied by C#, which C# chooses so that both operands have the same type. For example, in `i + u` with an `int` `i` and a `uint` `u`, both operands are converted to `long` (see the [Expressions](#expressions) section). Operators on integer types are defined by C# only for `int`, `uint`, `long`, `ulong`, `nint` and `nuint`, so the operands of a smaller type are always converted.

`/` and `%` are supported on unsigned integer types only: for non-negative operands, the Euclidean division of Dafny gives the same results as the truncating division of C#.

The following is informative. Dafny reports an error if it cannot prove that the right operand is not zero, where C# throws `DivideByZeroException`. As for an overflow, the toolchain reports it.

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses have the whole C# expression as their counterpart, and the Dafny operator has the C# operator as its counterpart, even when they are written differently.

`==` and `!=` with class, interface or array operands compare references. The type of one operand must be the type of the other operand, one of its bases, directly or indirectly, or the type of `null`.

`==` and `!=` on other types are translated as specified in their sections: strings (see the [Strings](#strings) section), records (see the [Record Equality](#record-equality) section), readonly record structures (see the [Structure Equality](#structure-equality) section), tuples (see the [Tuples](#tuples) section) and nullable value types (see the [Nullable Value Types](#nullable-value-types) section). Enums are compared as integers (see the [Enums](#enums) section).

`==` and `!=` with an operand of a type parameter type are supported only if the type parameter has the `class` constraint, which gives it the equality characteristic `(==)` (see the [Type Parameters](#type-parameters) section), and if both operands have that type parameter type. The values are then compared by reference, with the following translation result:

```text
(<<left>> <<operator>> <<right>>)
```

A type parameter type cannot be `null`, so the comparison of such an operand with `null` is not supported, for the reason given below. A comparison with `null` is supported only if the other operand has a type that can be `null` (see the [Types](#types) section): otherwise Dafny reports a warning that the comparison always gives the same result, and warnings fail compilation by default. There are two exceptions:
+ In a condition of a contract (see the [Contracts](#contracts) section), the comparison with `null` of a value whose type, as declared, cannot be `null` and is not a value type, including a type parameter type, is translated to the result that it always gives: `false` for `==`, and `true` for `!=`. The same applies to the constant pattern `null`, whose test is `false`, so that `x is not null` is translated to `!(false)`. Such a condition, as `<precondition cref="ArgumentNullException" condition="name is not null">`, states what the translation already assumes.
+ The guard `if (<<x>> is null) throw <<exception>>;` has an empty translation (see the [Argument Guards](#argument-guards) section).

When an operand of `==`, `!=` or `+` has the type `string`, the operator is translated to a call of a framework function of `System.String` (see the [Strings](#strings) section), with the following translation result:

```text
<<#string>>.<<#name>>(<<left>>, <<right>>)
```

Here `<<#string>>` is the hash of `T:System.String` with the `t_` prefix, and `<<#name>>` is the hash, with the `m_` prefix, of the following signature:

| C# operator | Signature |
| ----------- | --------- |
| `==` | `op_Equality(System.String,System.String)` |
| `!=` | `op_Inequality(System.String,System.String)` |
| `+` | `Concat(System.String,System.String)` |

Each operand must have the type `string` or be `null`. This excludes, for example, `"a" + 1`, where C# converts the `int` operand to `object`. `==` and `!=` compare the characters of the strings, as in C#, and `+` concatenates them, with `null` treated as `""`. A comparison with `null` is translated the same way, and is supported whether the other operand can be `null` or not.

Counterparts (see the [Token Mapping](#token-mapping) section): `<<#string>>`, `.`, `<<#name>>`, the parentheses and `,` have the C# operator as their counterpart.

When the whole binary expression has a constant value, such as `"a" + "b"`, it is translated as a constant instead (see the [Constants](#constants) section).

An operator declared by a class or a structure declared in the framework, other than `System.String`, as given by the semantic model, such as `op_LessThan(System.Version,System.Version)` for `<` on `System.Version`, is supported if the framework manifest lists it as a framework function. It is translated in the same way, with `<<#type>>` the name of the trait of the class, or of the datatype of the structure, and `<<#name>>` the hash, with the `m_` prefix, of the signature of the operator. A unary operator is translated in the same way, with one argument. This includes `==` and `!=` on such a class, which then compare as the operator does, rather than by reference. Other user-defined operators are not supported.

#### Bitwise and Shift Operators

The bitwise operators `&`, `|`, `^` and `~` on integer types, and the shift operators `<<`, `>>` and `>>>`, are translated to calls of functions of the framework, whose names are fixed and not hashed. C# defines these operators only on `int`, `uint`, `long`, `ulong`, `nint` and `nuint`, and converts the operands of smaller types, as for the arithmetic operators (see the [Binary Operators](#binary-operators) section). *t* is the translated type of the result: `int32`, `uint32`, `int64` or `uint64`. The bitwise operators on `bool` are translated as specified in the [Binary Operators](#binary-operators) section, and those on enums as specified in the [Bitwise Operators on Enums](#bitwise-operators-on-enums) section.

| C# | Translation result |
| -- | ------------------ |
| `<<x>> & <<y>>` | `BitAnd_<<t>>(<<x>>, <<y>>)` |
| `<<x>> \| <<y>>` | `BitOr_<<t>>(<<x>>, <<y>>)` |
| `<<x>> ^ <<y>>` | `BitXor_<<t>>(<<x>>, <<y>>)` |
| `~<<x>>` | `BitNot_<<t>>(<<x>>)` |
| `<<x>> << <<n>>` | `ShiftLeft_<<t>>(<<x>>, <<n>>)` |
| `<<x>> >> <<n>>` | `ShiftRight_<<t>>(<<x>>, <<n>>)` |
| `<<x>> >>> <<n>>` | `UnsignedShiftRight_<<t>>(<<x>>, <<n>>)` |

The bitwise functions are those of the [Bitwise Operators on Enums](#bitwise-operators-on-enums) section. For each type *t* of the list above, the framework also declares:

```text
function ShiftLeft_<<t>>(x: <<t>>, count: int32): <<t>>
function ShiftRight_<<t>>(x: <<t>>, count: int32): <<t>>
function UnsignedShiftRight_<<t>>(x: <<t>>, count: int32): <<t>>
```

Each function gives the result of the C# operator: the count is masked to its 5 low-order bits for a 32-bit type, and to its 6 low-order bits for a 64-bit type, and the bits shifted out are discarded, without overflow. `>>` shifts in copies of the sign bit for a signed type, and zeros for an unsigned type, and `>>>` always shifts in zeros. *n* has the type `int`, after the conversion that C# applies. The functions read no mutable state and have no precondition. The translations are expressions, translated in place, which can be used in a condition of a contract and in a lambda.

A compound assignment `&=`, `|=`, `^=`, `<<=`, `>>=` or `>>>=` is translated as specified in the [Expression Statement](#expression-statement) section, with the translation above for its operator, and with the conversions that C# applies to the target. A constant expression, such as `1 << 4`, is a constant (see the [Constants](#constants) section).

The following is informative. Dafny reasons about the results of these functions through their bodies, written with bitvector types, which can be slow to verify. The conversion of a result back to a smaller type, as in `b |= 1` with a `byte` `b`, is checked as any conversion: Dafny reports an error where it cannot prove that the result is in the range of the type.

Counterparts (see the [Token Mapping](#token-mapping) section): the name of the function, its parentheses and its `,` have the C# operator as their counterpart.

#### Checked and Unchecked Expressions

```text
checked(<<expression>>)
```

```text
unchecked(<<expression>>)
```

A `checked` expression is translated as *expression*: the toolchain already reports every possible overflow, in both contexts (see the [Types](#types) section).

An `unchecked` expression is translated as *expression*, except for the casts between integer types, `char` and enums in *expression*, outside of lambdas, which truncate the value as C# does, instead of being checked: such a cast `(<<type>>)<<value>>` is translated to `Wrap_<<t>>(<<value>> as int)` for an integer type or `char`, where *t* is the translated *type*, and to `(Wrap_<<u>>(<<value>> as int) as <<#enum>>)` for an enum whose underlying type is translated to *u*. The other operations of *expression*, such as `+` or `*`, are still checked: an overflow is reported, as in a checked context.

For each integer type *t* from `int8` to `uint64`, and for `char16`, the framework declares the function `function Wrap_<<t>>(x: int): <<t>>`, which gives the value of *t* that is equal to *x* modulo 2<sup>n</sup>, where *n* is the number of bits of *t*, as an unchecked conversion of C# does. It reads no mutable state and has no precondition.

`checked` and `unchecked` statements, which apply to a block, are not supported (see the [Statements](#statements) section). The value of a constant expression, such as `unchecked((byte)300)`, is computed by C# and is a constant (see the [Constants](#constants) section).

The following is informative. A cast that is meant to truncate, such as `(byte)(value >> 8)` to get a byte of a value, is reported by Dafny unless it can prove that the value is in range. Writing it in an `unchecked` expression, `unchecked((byte)(value >> 8))`, states the intent and gives the C# result.

Counterparts (see the [Token Mapping](#token-mapping) section): `Wrap_<<t>>`, its parentheses, `as int` and the conversion to the enum have the cast as their counterpart. The `checked` or `unchecked` keyword and its parentheses have no Dafny counterpart.

#### Conditional Operator

```text
<<condition>> ? <<whenTrue>> : <<whenFalse>>
```

Translation result:

```text
(if <<condition>> then <<whenTrue>> else <<whenFalse>>)
```

*condition* is an expression of type `bool`.

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses and `if` have the whole C# expression as their counterpart, `then` has `?`, and `else` has `:`.

#### Null-Coalescing Operator

```text
<<left>> ?? <<right>>
```

*left* must have a class, interface, `string` or array type. For a nullable value type, such as `int?`, see the [Nullable Value Types](#nullable-value-types) section.

If the type of *left* cannot be `null` (see the [Types](#types) section), the translation result is *left*, and *right* is ignored: no Dafny code is generated for it, and a call, a creation or a throw expression in it is not hoisted, and is allowed in a condition, in a lambda and in the expression of a function. This is the case of a guard clause on a parameter whose type cannot be `null`, such as `name ?? throw new ArgumentNullException(nameof(name))` in a nullable-enabled context. Dafny already knows that *left* is not `null`, so *right* cannot be evaluated, and a comparison of *left* with `null` would give a warning (see the [Binary Operators](#binary-operators) section).

Otherwise, the translation result is:

```text
(if <<left>> != null then <<left>> else <<right>>)
```

If *right* is a throw expression in the body of a function, see the [Function Guards](#function-guards) section. Otherwise, if *right* contains a hoisted call or creation, or is a throw expression, the expression is hoisted instead, as specified in the [Conditional Evaluation](#conditional-evaluation) section.

The following is informative. If *left* is a `string`, `!= null` compares references, as for any class, and not characters: this is the meaning of `??` in C#, and it is not affected by the rules on the `==` and `!=` operators on strings.

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses, `if`, `!=`, `null`, `then` and `else` have `??` as their counterpart. Both copies of *left* have the C# *left* as their counterpart.

#### Null-Conditional Operators

```text
<<receiver>>?<<access>>
```

*access* begins with `.<<name>>` or `[<<index>>]`, and continues with the rest of the chain, such as `.B.C` in `a?.B.C`, or `.M(x)` in `a?.M(x)`, as given by the syntax of the conditional access (`ConditionalAccessExpressionSyntax.WhenNotNull`). *access* applied to a value *v* is the expression obtained by replacing the leading `.` or `[` with `<<v>>.` or `<<v>>[`, and must be supported, as a field access, a property access, a call, an element access or a chain of them. A null-conditional operator used as the target of an assignment, as in `a?.B = c`, is not supported.

*receiver* must have a class, interface, `string` or array type, or a nullable value type. Its value *r* is evaluated once: if *receiver* is not a local variable, a parameter or a constant, it is first evaluated into a temporary variable, which is *r* (see the [Temporary Variables](#temporary-variables) section). *r* is then tested:
+ For a type that can be `null`, the test is `<<r>> != null`, and *access* is applied to *r*.
+ For a nullable value type, the test is `<<r>>.HasValue?`, and *access* is applied to `<<r>>.Value` (see the [Nullable Value Types](#nullable-value-types) section).
+ For a type that cannot be `null`, there is no test: the translation result is *access* applied to *r*, as for `??` (see the [Null-Coalescing Operator](#null-coalescing-operator) section).

The type of the expression is given by the semantic model, and *none* depends on the type of *access*:
+ For a type that can be `null`, the expression has the same type, and *none* is `null`.
+ For a nullable value type, the expression has the same type, and *none* is `NoValue`.
+ For another value type, the expression has the corresponding nullable value type, such as `int?` for `s?.Length`, *none* is `NoValue`, and the value of *access* is converted to it, as `HasValue(<<access>>)` in the translation results below.

If *access* applied to *r* contains no hoisted call or creation, no read that is hoisted because the statement contains a hoisted call or creation (see the [Order of Evaluation](#order-of-evaluation) section), and no null-conditional operator whose receiver is evaluated into a temporary variable, which must be evaluated only when *r* is not `null`, the translation result is the expression:

```text
(if <<test>> then <<access>> else <<none>>)
```

Otherwise, the expression is hoisted into a temporary variable of its type, as for the [Conditional Evaluation](#conditional-evaluation) section, with the hoisted statements of *access* inside the block:

```text
var <<temporary>>: <<type>>;
if <<test>>
{
    <<temporary>> := <<access>>;
}
else
{
    <<temporary>> := <<none>>;
}
```

An expression statement that is a null-conditional call of a method that returns `void`, such as `a?.Dispose();`, is translated to `if <<test>> { <<access>>; }`, with the statements of the call inside the block.

As in C#, the whole chain *access* is skipped when *r* is `null`: in `a?.B.C`, `.C` is not applied to `null` when `a` is `null`. A `?.` or `?[]` inside *access* is translated with the same rules, applied to the value of the access that precedes it.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of *test*, `if`, `then`, `else`, *none*, and of the statements added around *access*, have `?` as their counterpart. *access* follows the usual rules, with *r* as the receiver of its first part.

#### Throw Expression

```text
throw <<exception>>
```

A throw expression is supported in the following positions, where C# allows it:
+ As *whenTrue* or *whenFalse* of a conditional operator (see the [Conditional Operator](#conditional-operator) section).
+ As *right* of a null-coalescing operator (see the [Null-Coalescing Operator](#null-coalescing-operator) section).
+ As the expression body of a method, an accessor or a constructor (see the [Method](#method) section).
+ As the result of an arm of a `switch` expression, which is then hoisted (see the [Switch Expression](#switch-expression) section).

In the body of a function, only the throw expressions of the [Function Guards](#function-guards) section are supported. A throw expression in a lambda is not supported, since a supported lambda cannot contain one (see the [Lambda Expression](#lambda-expression) section). A throw expression in the condition of a contract is not supported, since nothing can be hoisted from a condition (see the [Conditions](#conditions) section).

In an operator, the operator expression is hoisted, and the throw expression is translated as the `throw` statement `throw <<exception>>;` in the block of its branch (see the [Conditional Evaluation](#conditional-evaluation) section). An expression body is converted to a body with that statement. In both cases, the `throw` statement is translated as specified in the [Throw Statement](#throw-statement) section: to `assert false;` for an `ArgumentException`, and to an exception exit otherwise.

#### Lambda Expression

```text
<<modifiers>> (<<parameters>>) => <<body>>
```

The pattern also stands for the form with a single parameter and no parentheses, `<<name>> => <<body>>`.

A lambda is supported only if it just computes a value: it reads no mutable state, has no effect, and its result depends only on its parameters and on values that don't change. This is checked as follows. A lambda given as an argument to a LINQ call is an exception, translated with the call (see the [LINQ Calls With Effects](#linq-calls-with-effects) section), and so is a lambda converted to a closure type (see the [Closures](#closures) section).

The lambda must be converted to a `System.Func` type, as given by the semantic model (see the [Function Types](#function-types) section). A lambda converted to a closure type gives a closure, with other rules (see the [Closures](#closures) section). A lambda converted to another delegate type or to an expression tree is not supported, nor is an anonymous method written with the `delegate` keyword.

*modifiers*: `static` is ignored, and other modifiers, such as `async`, are not supported.

*parameters*: the type of each parameter is obtained from the semantic model, whether it is written or not. A parameter must have no modifier, no attribute other than those that the [Attributes](#attributes) section ignores, and no default value, and must not be a discard `_`.

*body*: an expression, or a block that contains only a `return` statement with a value. This expression is the computed expression. It can contain only:
+ Constants, the parameters of the lambda, and the parameters of the enclosing method or of enclosing lambdas.
+ Local variables of the enclosing method, if the variable is initialized in its declaration, and is not the target of an assignment, an increment or a decrement anywhere in the method. This includes `foreach` iteration variables, and `catch` variables. In the condition of a loop invariant (see the [Loop Invariants](#loop-invariants) section) or of an assertion (see the [Assertions](#assertions) section), a lambda can also contain any other local variable of the enclosing method that is in scope.
+ Accesses to `readonly` fields, instance or static, including through `this`, since they are translated to `const` fields, which can be read without reading mutable state.
+ The operators of the [Unary Operators](#unary-operators), [Binary Operators](#binary-operators), [Bitwise and Shift Operators](#bitwise-and-shift-operators), [Conditional Operator](#conditional-operator) and [Null-Coalescing Operator](#null-coalescing-operator) sections, and the conversions of the [Expressions](#expressions) and [Cast Expression](#cast-expression) sections, except `==` and `!=` on records and structures whose equality function is not state-free (see the [Record Equality](#record-equality) section).
+ Patterns that compare a value with constants, such as `x is not null` or `x is >= '0' and <= '9'`. A pattern that declares a variable or reads a property is not supported.
+ Calls of framework functions that the framework manifest lists as reading no mutable state, such as most members of `System.String`, and `ArrayLength`.
+ `typeof` expressions (see the [Typeof Expression](#typeof-expression) section).
+ Indices from the end and ranges on a `string`, such as `s[^1]` or `s[..n]`, which are calls of the framework functions `get_Length`, `get_Chars(System.Int32)` and `Substring` (see the [Ranges and Indices From the End](#ranges-and-indices-from-the-end) section), when these functions read no mutable state. Ranges on a span, such as `s[1..]`, which are calls of the framework functions `get_Length` and `Slice`, which read no mutable state, are supported too, while indices from the end on a span read its elements. Indices from the end and ranges on an array read its elements, and a range creates an array: they are not supported.
+ Reads of properties whose `get` accessor is a state-free pure getter (see the [Pure Getters](#pure-getters) section), such as a get-only or `init` auto-property of a record, or an external getter of an auto-property that reads no mutable state (see the [External Types](#external-types) section).
+ Calls of state-free pure methods (see the [Pure Methods](#pure-methods) section), whose receiver and arguments satisfy these rules.
+ LINQ chains and queries (see the [LINQ](#linq) section), whose arguments satisfy these rules, on a source whose sequence reads no mutable state: a framework collection whose `Elements` function the framework manifest lists as reading no mutable state, such as an immutable collection, a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), or a chain on such a source. The sequence of an array reads its elements, which can change.
+ Collection expressions of a framework collection that is a readonly structure, such as `[]` for `ImmutableArray<T>`, and the `ToImmutableArray()` materialization, whose parts satisfy these rules (see the [Spread Elements](#spread-elements) section).
+ Other lambdas, which must satisfy the same rules, and invocations of `Func` values (see the [Invocation](#invocation) section).

This excludes, among others, the access to a field that is not `readonly` or to an array element, any property access other than a call of a framework function or a read of a state-free pure getter, calls of methods other than state-free pure methods, creations, assignments and throw expressions. Since none of them can occur, nothing is hoisted from a lambda, and a lambda cannot throw.

Translation result:

```text
((<<#parameter1>>: <<type1>>, ..., <<#parameterN>>: <<typeN>>) => <<expression>>)
```

Here each `<<#parameter>>` is the hash of a parameter, with the `p_` prefix (see the [Identifiers](#identifiers) section), each *type* is its type, translated as specified in the [Types](#types) section, and *expression* is the computed expression, translated as specified in the [Expressions](#expressions) section. A lambda with no parameter gives `(() => <<expression>>)`.

A lambda is an expression, translated in place: it is not hoisted, and it can be used in a condition of a contract.

The following is informative:
+ C# captures variables, not values: a lambda sees the assignments made to a captured variable after its creation. Dafny captures values. The rule on captured local variables makes both identical, since a captured variable never changes after its declaration, and parameters are never assigned (see the [Parameters](#parameters) section). The condition of a loop invariant or of an assertion is evaluated where it is written, and a lambda written in it is used only during that evaluation, by a LINQ query or a call of a pure method: no assignment can happen between the creation of the lambda and its use, so both see the current value of the variable. A lambda stored in a `Func` variable is not written in the condition, and the rule applies to it as anywhere else.
+ A total arrow type requires the lambda to be defined for all the values of its parameters. Dafny reports an error, in the lambda, for an expression that can overflow or that calls a framework function whose precondition may not hold, for some values of the parameters. For example, `x => x + 1` is reported, since `x + 1` overflows if `x` is `int.MaxValue`.
+ A lambda that needs a value read from mutable state, such as a field, can be written with that value first copied to a local variable that is never assigned again.

Counterparts (see the [Token Mapping](#token-mapping) section): the outer parentheses and `=>` have the C# `=>` as their counterpart. Each parameter declaration has the parameter name as its counterpart, and the inner parentheses have the C# parentheses, or the parameter name for a single parameter without parentheses.

#### Function Types

`System.Func<<<parameterTypes>>, <<resultType>>>` is translated to a total arrow type:

| C# type | Translation |
| ------- | ----------- |
| `Func<<<resultType>>>` | `() -> <<resultType>>` |
| `Func<<<parameterType>>, <<resultType>>>` | `<<parameterType>> -> <<resultType>>` |
| `Func<<<parameterType1>>, ..., <<parameterTypeN>>, <<resultType>>>` | `(<<parameterType1>>, ..., <<parameterTypeN>>) -> <<resultType>>` |

Each type is translated as specified in the [Types](#types) section. A parameter type or a result type that is itself an arrow type is enclosed in parentheses, such as `int32 -> (int32 -> bool)`.

A Dafny arrow type cannot be `null`. A `Func` type that can be `null` (see the [Types](#types) section) is therefore not supported, nor is a comparison of a `Func` value with `null` or with another `Func` value. A `Func` type cannot be the type argument of a type parameter with the `class` constraint, since an arrow type is not a reference type.

The other delegate types, the closure types, such as `Action`, `Predicate<T>`, `Comparison<T>` and the delegate types declared in the compilation, are specified in the [Delegate Types](#delegate-types) section. Events are not supported. The conversion of a method group to a `Func` type, such as `Func<int, int> f = Math.Abs;`, is not supported, nor are conversions between `Func` types that rely on variance. The exception is the method group of a framework function that reads no mutable state and is not generic, such as `parameters.Contains` for an `ImmutableArray<string>` `parameters`, or of a state-free pure method that is not generic (see the [Pure Methods](#pure-methods) section), whose receiver, if any, a lambda can capture: it is translated as the equivalent lambda, `((i_<<m>>: <<type1>>, ...) => <<receiver>>.<<#name>>(i_<<m>>, ...))`, where the types are those of the parameters of the `Func` type and `i_<<m>>` are bound variables, as those of the LINQ queries (see the [LINQ](#linq) section).

The tokens of a translated function type have the C# type as their counterpart.

#### Delegate Types

A delegate type other than a `Func` type is a closure type, whose values are closures (see the [Closures](#closures) section). A closure type is supported if it is declared in the [CAWD framework](#cawd-framework), as the action types, `System.Action` and `System.Action<T1, ..., Tn>` for *n* from 1 to 16, `System.Predicate<T>` and `System.Comparison<T>`, or if it is declared in a compilation of the list. Another delegate type, such as a delegate type of an external assembly, is not supported (`UnsupportedDelegateType`), nor are events.

A closure type is a trait, named as a class, with the `t_` prefix, followed by `?` if the type can be `null`, then by *typeArguments* (see the [Types](#types) section), with a single method, `Invoke`, named as any method (see the [Identifiers](#identifiers) section):

```text
trait <<#delegate>><<typeParameters>> extends object
{
    method <<#Invoke>>(<<#arg1>>: <<type1>>, ..., <<#argN>>: <<typeN>>) returns (result: <<returnType>>)
        modifies (iset o: object {:nowarn} | true)
}
```

`returns (result: <<returnType>>)` is omitted when `Invoke` returns `void`, as for the action types. `Invoke` has no contract, the frame clause of all methods (see the [Frame](#frame) section), and cannot throw (see the [Throwing Methods](#throwing-methods) section). Its parameters have the names of the parameters of `Invoke` in .NET: `obj` for `Action<T>` and `Predicate<T>`, `arg1` to `argN` for the other action types, `x` and `y` for `Comparison<T>`, and the names of the declaration for a declared delegate type.

A delegate type declared in a compilation of the list is translated to this trait, in its own `DafnyFile`, named after the trait, whose *typeParameters* are those of its containing types, then its own, with their bounds (see the [Type Parameters](#type-parameters) section). Its only supported modifiers are the accessibility modifiers (`UnsupportedModifier`). A variant type parameter, declared with `in` or `out`, a `ref`, `out` or `in` parameter of `Invoke`, or a result returned by reference, is not supported (`UnsupportedDelegateType`).

A value of a closure type is a reference: its type can be `null`, as a class type, and it can be compared with `null`. A comparison of two values of a closure type is not supported (`FunctionComparison`), since C# compares their targets and methods, not their references. The same applies to a comparison of tuples with an element of a delegate type, and to the LINQ method `Contains` on elements of a delegate type.

An invocation of a value of a closure type, `<<delegate>>(<<arguments>>)` or `<<delegate>>.Invoke(<<arguments>>)`, is the call of its `Invoke` method, translated as a call of a method that cannot throw (see the [Call](#call) section): it is hoisted, and Dafny learns nothing from it, except that any object may have changed, and, for a delegate that returns a value, that the value has its type. `<<delegate>>?.Invoke(<<arguments>>)` follows the [Null-Conditional Operators](#null-conditional-operators) section.

A value of a closure type is created by the conversion of a lambda or of a method group to the type, which gives a closure (see the [Closures](#closures) section).

#### Closures

A lambda or a method group converted to a closure type gives a closure: a Dafny class that implements the trait of the closure type, whose `Invoke` method runs the body of the lambda or calls the method. Each conversion is translated to the creation of an instance of its class, whose fields hold the captured variables.

The class of a closure is written in the `DafnyFile` of the type that contains the conversion, after the declarations of the type:

```text
class <<#closure>><<typeParameters>> extends <<#delegate>><<typeArguments>>
{
    const <<#captured1>>: <<capturedType1>>
    ...
    const <<#capturedN>>: <<capturedTypeN>>

    constructor(<<#captured1>>: <<capturedType1>>, ..., <<#capturedN>>: <<capturedTypeN>>)
    {
        this.<<#captured1>> := <<#captured1>>;
        ...
        this.<<#capturedN>> := <<#capturedN>>;
    }

    method <<#Invoke>>(<<#arg1>>: <<type1>>, ..., <<#argM>>: <<typeM>>) returns (result: <<returnType>>)
        modifies (iset o: object {:nowarn} | true)
    {
        <<body>>
    }
}
```

*closure* is the hash of the documentation comment ID of the member that contains the conversion, followed by `/=>` and the position of the conversion among the closures of the member, counted from 1 in the order of the source, with the `r_` prefix. *typeParameters* are the type parameters of the type that contains the conversion, then those of the member, of the local functions and of the lambdas that contain it, from the outermost, with their bounds (see the [Type Parameters](#type-parameters) section), so that the class can be used wherever the conversion is. *typeArguments* are the type arguments of the closure type. The parameters of `Invoke` have the names of the parameters of `Invoke` in the trait, since Dafny requires an overriding method to keep them, and the types of the parameters of `Invoke` for the closure type, and its result is omitted when `Invoke` returns `void`.

A closure can't throw: a lambda whose body can throw, decided as for a method (see the [Throwing Methods](#throwing-methods) section), or a method group whose method can throw, is not supported (`ThrowingClosure`).

The creation of a closure is hoisted as the creation of an object (see the [Call Hoisting](#call-hoisting) section):

```text
var <<temporary>>: <<#delegate>><<typeArguments>> := new <<#closure>><<typeParameters>>(<<value1>>, ..., <<valueN>>);
```

where each *value* is the value of a captured variable, in the order of the fields, and *typeParameters* are the names of the type parameters of the class. The value of the conversion is *temporary*.

##### Lambdas

A lambda converted to a closure type has the *modifiers* and the *parameters* of the [Lambda Expression](#lambda-expression) section. Its *body* is an expression, translated as an expression statement, or as `result := <<expression>>;` when `Invoke` returns a value, or a block, translated as the body of a method that returns no value, or that returns the result of `Invoke`: a `return;` statement leaves `Invoke`, and a `return <<value>>;` statement assigns *result* and leaves it. The rules of the [Lambda Expression](#lambda-expression) section on the computed expression don't apply: the body can read and modify any state, call methods and create objects, as a method body. Each parameter of the lambda is declared at the beginning of the body of `Invoke` as a local variable, `var <<#parameter>>: <<type>> := <<#arg>>;`, initialized with the parameter of `Invoke` at the same position, so that *body* uses it unchanged. A lambda that declares a local function, or that calls one, is not supported (`UnsupportedCapture`): a local function is a method of the containing type, which receives the variables it captures from its caller.

The captured variables of a lambda are the variables declared outside the lambda that the lambda uses, directly or in a lambda or a local function that it contains, in the order of their declaration, followed by `this` if the lambda uses it, explicitly or implicitly:
+ `this` is held in the `Receiver` field, whose type is the type that contains the lambda, translated without `?`. In *body*, `this` is translated as `Receiver`, and the members of the containing type are accessed through it.
+ A parameter, or a local variable that is initialized in its declaration and that is not the target of an assignment, an increment or a decrement after it, is copied: its field has its type, or the type `BoundedSeq<<<elementType>>>` for a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), and its value is the variable.
+ Another local variable is boxed (see below): its field has the type `Cell<<<type>>>`, and its value is the cell of the variable.

A captured parameter of a primary constructor is not a captured variable of the lambda: it is a field of `this`, which the lambda uses implicitly (see the [Primary Constructors](#primary-constructors) section).

The field of a captured variable has the hash of the variable as its name, so that *body* uses it unchanged.

A local variable is boxed if a lambda converted to a closure type captures it, and if it is the target of an assignment, an increment or a decrement after its declaration, in the member or in a lambda. Such a variable lives in a cell, an object of the `Cell<T>` class of the [CAWD framework](#cawd-framework), which has a single mutable field, `Value`, so that the member and the closures see the same variable, as in C#:
+ Its declaration is translated to `var <<#name>>: Cell<<<type>>> := new Cell<<<type>>>(<<value>>);`, where *value* is its initializer. A boxed variable must have an initializer.
+ Each use of the variable, in the member or in a closure, is translated to `<<#name>>.Value`, and each assignment to `<<#name>>.Value := <<value>>;`.

A boxed variable cannot be passed as an `out` or `ref` argument, and a pattern variable, an iteration variable, a `catch` variable or a resource of a `using` statement cannot be boxed (`UnsupportedCapture`). A boxed variable cannot be captured by a local function either, as any variable that is assigned (`LocalFunctionCapture`, see the [Local Function Statement](#local-function-statement) section).

##### Method Groups

A method group converted to a closure type, `<<receiver>>.<<name>>` or `<<name>>`, gives a closure whose `Invoke` method calls the method with the parameters of `Invoke`, and assigns its result to *result* when `Invoke` returns a value. A method with a sequence parameter or a copied sequence parameter (see the [Sequence Parameters](#sequence-parameters) and [Copied Sequences](#copied-sequences) sections) is not supported:

```text
result := Receiver.<<#method>>(<<#arg1>>, ..., <<#argM>>);
```

or, for a static method, the call of a static method (see the [Static Methods](#static-methods) section). The method must be resolved as for a call (see the [Referenced Assemblies](#referenced-assemblies) section), must return `void` when `Invoke` returns `void`, and the type that `Invoke` returns otherwise, must have no `out` or `ref` parameter, no type parameter, and must not be a local function, an extension member or a method of a structure (`MethodGroupConversion`). For an instance method, the receiver, `this` if it is not written, is evaluated at the conversion and held in the `Receiver` field, whose type is the type of the receiver, translated without `?`: Dafny reports an error if it cannot prove that the receiver is not `null`, where C# throws `ArgumentException`.

The following is informative:
+ The `Invoke` method of a closure is verified as any method, with the frame of all objects and no precondition: it must be correct for all the values of its parameters and of its captured variables. A call of `Invoke` tells the caller nothing, as the call of a method without postcondition. For example, the comparison given to `List<T>.Sort(Comparison<T>)` can be called with any two elements, in any order.
+ After a call, Dafny forgets the value of a boxed variable, as of any field, since a closure can have changed it. A variable that doesn't need to change can be copied instead, by assigning it only in its declaration.
+ A local variable declared in the body of a loop is a new variable at each iteration, in C# as in the translation, which creates a new cell at each execution of its declaration.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the class of a closure, other than *body*, have the `=>` of the lambda or the method group as their counterpart, the tokens of the creation have the lambda or the method group, and the tokens of the declaration and of the uses of a boxed variable have the C# tokens of the variable.

#### Invocation

```text
<<function>>(<<arguments>>)
```

```text
<<function>>.Invoke(<<arguments>>)
```

*function* is an expression of a `Func` type. Translation result:

```text
<<function>>(<<arguments>>)
```

*arguments* are translated as the arguments of a call (see the [Call](#call) section). An invocation is an expression: it is translated in place, and not hoisted, since a lambda has no effect. It can be used in a condition of a contract. If *function* is a field access, the rule for field accesses of the [Order of Evaluation](#order-of-evaluation) section applies to it.

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses have the C# parentheses as their counterpart. `.Invoke` has no Dafny counterpart.

#### LINQ

A LINQ call is a call of an extension method of `System.Linq.Enumerable` or of `System.Linq.ImmutableArrayExtensions`, of the extension method `ToImmutableArray` of `System.Collections.Immutable.ImmutableArray`, or of the generic extension methods `Contains` of `System.MemoryExtensions` that take a `ReadOnlySpan<T>` or a `Span<T>` and a value of type `T`, and an optional comparer whose argument is omitted, which C# selects when `T` doesn't implement `IEquatable<T>`, as given by the semantic model, in its reduced form `<<source>>.<<name>>(<<arguments>>)`. These classes don't need to be declared in the framework, and the rule on symbols with no source doesn't apply to these calls. LINQ calls are translated to Dafny expressions on sequences, so that nothing is evaluated lazily, and only the methods listed in this section are supported, with the overloads described.

A source is one of the following, each with its sequence, an expression of type `seq<<<elementType>>>`:
+ An expression of a single-dimensional array type, whose sequence is `<<source>>[..]`. The implicit span conversion of an array, which C# applies to the receiver of a `Contains` method of `System.MemoryExtensions`, is ignored: the source is the array.
+ A sequence parameter, whose sequence is the parameter itself (see the [Sequence Parameters](#sequence-parameters) section).
+ An expression of a framework collection, a type that the framework manifest lists as a collection (see the [Foreach Statement](#foreach-statement) section), whose sequence is `<<source>>.Elements()`.
+ A chain, whose sequence is given below.

A chain is a call of one of the following methods on a source. Its sequence is given by the table, where *s* is the sequence of the source, *f* and *p* are the translations of the lambda or the `Func` value given as argument (see the [Lambda Expression](#lambda-expression) and [Function Types](#function-types) sections), *x* is the translation of an element, *t* is the sequence of another source, and *n* is the translation of an expression of type `int`:

| C# | Sequence |
| -- | -------- |
| `Select(<<f>>)` | `LinqSelect(<<s>>, <<f>>)` |
| `Where(<<p>>)` | `LinqWhere(<<s>>, <<p>>)` |
| `Append(<<x>>)` | `(<<s>> + [<<x>>])` |
| `Concat(<<t>>)` | `(<<s>> + <<t>>)` |
| `Skip(<<n>>)` | `<<s>>[LinqClamp(<<n>>, \|<<s>>\|)..]` |
| `Take(<<n>>)` | `<<s>>[..LinqClamp(<<n>>, \|<<s>>\|)]` |
| `Reverse()` | `LinqReverse(<<s>>)` |

A chain must be consumed in the expression where it is written: it must be the source of another chain, the source of a query, the source of a materialization, the source of a spread element (see the [Spread Elements](#spread-elements) section), the collection of a `foreach` statement, the argument of a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), or the argument of `List<T>.AddRange` (see the [Copied Sequences](#copied-sequences) section). A chain that is stored, passed as another argument or returned, as a value of type `IEnumerable<T>`, is not supported. The overloads of `Select` and `Where` whose lambda takes the index of the element are not supported.

A query is a call of one of the following methods on a source, translated to an expression of the type of its result, where *eq(a, b)* is the translation of `<<a>> == <<b>>` for the element type, as specified in the [Binary Operators](#binary-operators) section, which must be supported, as `EqualityComparer<T>.Default` compares them in C#:

| C# | Translation result |
| -- | ------------------ |
| `Any()` | `(\|<<s>>\| > 0)` |
| `Any(<<p>>)` | `(exists i_<<m>> {:nowarn} \| <<lo>> <= i_<<m>> < <<hi>> :: <<p>>(<<e>>))` |
| `All(<<p>>)` | `(forall i_<<m>> {:nowarn} \| <<lo>> <= i_<<m>> < <<hi>> :: <<p>>(<<e>>))` |
| `Count()` | `(\|<<s>>\| as int32)` |
| `Count(<<p>>)` | `(\|LinqWhere(<<s>>, <<p>>)\| as int32)` |
| `Contains(<<x>>)` | `(exists i_<<m>> {:nowarn} \| <<lo>> <= i_<<m>> < <<hi>> :: eq(<<e>>, <<x>>))` |
| `First()` | `<<s>>[0]` |
| `First(<<p>>)` | `LinqWhere(<<s>>, <<p>>)[0]` |
| `FirstOrDefault()` | `(if \|<<s>>\| > 0 then <<s>>[0] else <<default>>)` |
| `FirstOrDefault(<<p>>)` | `(if \|LinqWhere(<<s>>, <<p>>)\| > 0 then LinqWhere(<<s>>, <<p>>)[0] else <<default>>)` |
| `SequenceEqual(<<t>>)` | `(\|<<s>>\| == \|<<t>>\| && forall i_<<m>> {:nowarn} \| 0 <= i_<<m>> < \|<<s>>\| :: eq(<<s>>[i_<<m>>], <<t>>[i_<<m>>]))` |
| `Sum()` | `LinqSum<<suffix>>(<<s>>)` |
| `Sum(<<f>>)` | `LinqSum<<suffix>>(LinqSelect(<<s>>, <<f>>))` |
| `MaxBy(<<f>>)` | `LinqMaxBy<<suffix>>(<<s>>, <<f>>)`, or `(if \|<<s>>\| > 0 then LinqMaxBy<<suffix>>(<<s>>, <<f>>) else <<default>>)` for an element type that can be `null` |
| `Aggregate(<<f>>)` | `LinqReduce(<<s>>, <<f>>)` |
| `Aggregate(<<seed>>, <<f>>)` | `LinqAggregate(<<s>>, <<seed>>, <<f>>)` |
| `Aggregate(<<seed>>, <<f>>, <<r>>)` | `(<<r>>)(LinqAggregate(<<s>>, <<seed>>, <<f>>))` |

In the quantifiers of `Any(<<p>>)`, `All(<<p>>)` and `Contains(<<x>>)`, *e* is the element of the source at the index `i_<<m>>`, from *lo* included to *hi* excluded, as given by the *indexed form* of the source:
+ A source of a single-dimensional array type has the element `<<source>>[i_<<m>>]`, from `0` to `<<source>>.Length`, where *source* is the translation of the array, without `[..]`.
+ `Take(<<n>>)` on a source whose indexed form is *e*, *lo* and *hi* has the element *e*, from *lo* to `(<<lo>> + LinqClamp(<<n>>, <<hi>> - <<lo>>))`.
+ `Skip(<<n>>)` on such a source has the element *e*, from `(<<lo>> + LinqClamp(<<n>>, <<hi>> - <<lo>>))` to *hi*.
+ Any other source has the element `<<s>>[i_<<m>>]`, from `0` to `|<<s>>|`, where *s* is its sequence.

When *lo* is `0`, `(<<lo>> + LinqClamp(<<n>>, <<hi>> - <<lo>>))` is written `LinqClamp(<<n>>, <<hi>>)`. For example, `values.Take(count).All(x => x <= bound)` on an array `values` is translated to `(forall i_1 {:nowarn} | 0 <= i_1 < LinqClamp(count, values.Length) :: ((x: int32) => (x <= bound))(values[i_1]))`, with the hashes of the names.

The following is informative. The sequence of an array, `<<source>>[..]`, is a value that Dafny relates to the elements of the array, `<<source>>[k]`, only for the indices *k* where the term `<<source>>[..][k]` occurs, and a slice such as `<<s>>[..<<n>>]` is related to *s* in the same way. The statements of a body read the elements of an array directly, such as in the translation of a `foreach` statement or of an element access. A quantifier over `<<source>>[..]` or over a slice, in a precondition or in a loop invariant, was then used by the verifier only by chance, while a quantifier over the elements of the array, with the trigger `<<source>>[i_<<m>>]`, is used whenever an element is read. The application of a lambda written in place to the element, `((x: T) => ...)(<<source>>[i_<<m>>])`, doesn't prevent it.

*default* is the default value of the element type (see the [Fields](#fields) section), which must have one: for a type that cannot be `null`, the result of `FirstOrDefault` has the type that can be `null`, as given by the semantic model, and *default* is `null`. The overloads that take an `IEqualityComparer<T>` or a default value are not supported, except when the comparer is an optional parameter whose argument is omitted, or `null`, which selects the default comparer, as for `ImmutableArrayExtensions.SequenceEqual`, or `StringComparer.Ordinal` for a sequence of strings, which compares them as their `==` operator does. Such a comparer is not translated, and it is not a read of mutable state in a lambda or in the `Equals` method of a record (see the [Lambda Expression](#lambda-expression) and [Record Equality](#record-equality) sections), such as in `TypeArguments.SequenceEqual(other.TypeArguments, StringComparer.Ordinal)`. Another comparer, such as `StringComparer.OrdinalIgnoreCase`, is not supported.

`Sum` is supported for elements of type `int` or `long`, and `MaxBy` for keys of type `int` or `long`, compared as `Comparer<TKey>.Default` does, and *suffix* is `Int32` or `Int64`, the type of the elements of `Sum` or of the keys of `MaxBy`. The other overloads, such as `Sum` on `double` or on `int?`, and `MaxBy` with a comparer, are not supported. For `MaxBy`, *default* is `null`: on an empty source, C# returns `null` when the element type can be `null`, a reference type or a nullable value type, and throws `InvalidOperationException` otherwise, which is the precondition of `LinqMaxBy<<suffix>>` that the sequence is not empty. An element type that is a type parameter not known to be a reference type or a value type is not supported.

The function of `Aggregate` takes the accumulator and an element, and its result selector the result of the fold, as lambdas or `Func` values. Without a seed, `InvalidOperationException`, thrown for an empty source, is the precondition of `LinqReduce` that the sequence is not empty.

A materialization is a call of `ToArray()`, `ToList()` or `ToImmutableArray()` on a source, translated as the collection expression `[..<<source>>]` of the result type, as specified in the [Spread Elements](#spread-elements) section. Other materializations, such as `ToDictionary` or `ToHashSet`, are not supported.

In a `foreach` statement, a chain as *collection* is translated as a collection that is not an array, with its sequence in place of `<<collection>>.Elements()` (see the [Foreach Statement](#foreach-statement) section).

Sources, chains and queries are expressions, translated in place and not hoisted, which can be used in a condition of a contract. *s* and *t* are written several times, which is equivalent to evaluating them once, since their calls and creations are hoisted and a translated lambda has no effect. The calls and creations in the sources and in the arguments are hoisted before the statement, in the order of evaluation of C#, and a source that reads fields or array elements follows the rule for field accesses (see the [Order of Evaluation](#order-of-evaluation) section). A materialization to an array or a class is a creation, which is hoisted as any creation, while a materialization to a structure is an expression.

`i_<<m>>` is a bound variable, where *m* is a decimal number, starting at 1 for each method or constructor and incremented for each bound variable. The names `i_` followed by a decimal number cannot clash with hashed identifiers, and are not stored in `IdentifiersHashTable`. The attribute `{:nowarn}` silences the warning that Dafny reports for a quantifier without trigger, which happens when *s* or *e* contains a lambda, since a term that contains a lambda cannot be a trigger, and when the argument is a `Func` value rather than a lambda.

The translation relies on the following functions of the framework, whose names are fixed and not hashed:
+ `LinqWhere<T>(s: seq<T>, p: T -> bool): seq<T>`, which returns the elements of *s* for which *p* is true, in order. Its postconditions state that its length is at most that of *s*, and that each of its elements is an element of *s* for which *p* is true.
+ `LinqClamp(n: int32, length: int): int`, which returns `0` if *n* is negative, *length* if *n* is greater than *length*, and *n* otherwise, as `Skip` and `Take` handle a count out of range.
+ `LinqSelect<T, R>(s: seq<T>, f: T -> R): seq<R>`, which returns the results of *f* on the elements of *s*, in order. Its postconditions state that its length is that of *s*, and that each of its elements is the result of *f* on the element of *s* at the same index.
+ `LinqReverse<T>(s: seq<T>): seq<T>`, which returns the elements of *s* in reverse order. Its postconditions state that its length is that of *s*, and that its element at index *i* is the element of *s* at index `|s| - 1 - i`.
+ `LinqSumInt32(s: seq<int32>): int32` and `LinqSumInt64(s: seq<int64>): int64`, which return the sum of the elements of *s*. Their precondition states that the sum of the positive elements and the sum of the negative elements are in the range of the result type: C# throws `OverflowException` when a partial sum overflows, and .NET can add the elements of an array or a list in several lanes, in an order that is not specified, so that the sums of the elements of each sign bound every partial sum.
+ `LinqMaxByInt32<T>(s: seq<T>, k: T -> int32): T` and `LinqMaxByInt64<T>(s: seq<T>, k: T -> int64): T`, which return the first element of *s* with the largest key, as .NET does. Their precondition states that *s* is not empty, and their postconditions that the result is an element of *s* whose key is at least that of each element of *s*.
+ `LinqAggregate<T, A>(s: seq<T>, seed: A, f: (A, T) -> A): A`, which folds the elements of *s* from the left with *f*, starting from *seed*, as .NET does, and `LinqReduce<T>(s: seq<T>, f: (T, T) -> T): T`, whose precondition states that *s* is not empty, which folds the elements after the first one, starting from the first one.

`Select` and `Reverse` are translated to functions rather than to sequence constructors such as `seq(|<<s>>|, i => <<f>>(<<s>>[i]))`, since *s* would then be read in a lambda, and Dafny requires a `reads` clause for a lambda that reads the elements of an array, as in `<<array>>[..]`, while a translated `Func` lambda that contains a chain must read no mutable state.

The following is informative:
+ `First()` and `First(<<p>>)` throw `InvalidOperationException` in C# when no element matches. In the translation, Dafny reports an error if it cannot prove that the sequence is not empty, as for an index out of range.
+ `Count()` and `Count(<<p>>)` convert the length to `int32`. Dafny reports an error if it cannot prove that the length is in the range of `int32`, which holds for arrays and framework collections, but not necessarily for a chain built with `Append` or `Concat`, where C# throws `OverflowException`.
+ The functions of `Sum`, `MaxBy` and `Aggregate` are recursive, with a fuel that lets Dafny evaluate them on the elements of a short collection, such as a collection expression. On a longer sequence, or one whose elements are not known, the precondition of `Sum` usually needs an induction, which the translated code cannot state: Dafny then reports that it cannot prove the precondition.
+ In C#, a chain consumed by `foreach` is evaluated as the loop runs, so that a change to the source in the body can be visible in later iterations. The translation evaluates it once, before the loop, as for the elements of a framework collection (see the [Foreach Statement](#foreach-statement) section). For an array source, the translation therefore doesn't see a change to a later element made in the body, which C# would see.
+ With C# 14, `Contains` on an array binds to the `Contains` method of `System.MemoryExtensions`, through the implicit span conversion, when `System` is imported in the same scope as `System.Linq` or in an inner one. The method of `System.MemoryExtensions` requires `T` to implement `IEquatable<T>`, and compares the elements with its `Equals` method, which `EqualityComparer<T>.Default` calls too: both give the same result, and the translation is the same. On a span, which is not an `IEnumerable<T>`, only the method of `System.MemoryExtensions` applies, and the source is a framework collection.
+ Since the lambdas given to LINQ calls that are not stateful are total functions without effects, the number of times C# calls them, and their order, cannot be observed, and translating a chain to a sequence gives the same elements.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation of a LINQ call, outside the translated source and arguments, have the name of the method as their counterpart. For a source, `[..]` and `.Elements()` have the source as their counterpart.

##### Frozen Collections

The extension methods `ToFrozenDictionary` of `System.Collections.Frozen.FrozenDictionary`, with a key selector and with or without an element selector, and `ToFrozenSet` of `System.Collections.Frozen.FrozenSet`, called on a source of a LINQ call (see the [LINQ](#linq) section), are translated as creations, although their parameter of type `IEnumerable<T>` is not supported otherwise:

```text
<<source>>.ToFrozenDictionary(<<keySelector>>, <<elementSelector>>, <<comparer>>)
<<source>>.ToFrozenSet(<<comparer>>)
```

Translation results, hoisted as any creation:

```text
FrozenDictionaryOf(LinqSelect(<<s>>, <<keySelector>>), LinqSelect(<<s>>, <<elementSelector>>))
FrozenSetOf(<<s>>)
```

*s* is the sequence of *source*, and *keySelector* and *elementSelector* are translated as the function of a chain. Without an element selector, the values are the elements of *s*. `FrozenDictionaryOf` and `FrozenSetOf` are methods of the [CAWD framework](#cawd-framework) that create the collection. *comparer* must be omitted, `null`, or a static property of `StringComparer`, such as `StringComparer.Ordinal`: the comparer of a frozen collection is not known to Dafny, and it is not translated. `ToFrozenDictionary` throws `ArgumentException` when the comparer finds two equal keys, which a precondition cannot exclude: unlike the `ArgumentException` of other methods (see the [Throwing Methods](#throwing-methods) section), it is an exception exit, and `FrozenDictionaryOf` returns an `Outcome`. `ToFrozenSet` cannot throw. The overload of `ToFrozenDictionary` that takes a sequence of `KeyValuePair<TKey, TValue>` without selectors is not supported.

The tokens added have the name of the method as their counterpart.

##### LINQ Calls With Effects

A lambda given as an argument to a LINQ call is stateful if it doesn't satisfy the rules of the computed expression of the [Lambda Expression](#lambda-expression) section: it reads mutable state, calls a method, creates an object or assigns. A LINQ call is stateful if a lambda given to it, or to a chain of its source, at any depth, is stateful. A stateful LINQ call is translated to a loop over the elements of its source, hoisted before the statement that contains it, which evaluates the lambdas as C# does: one element at a time, through all the chain, and only until the result is known. A LINQ call that is not stateful is translated as specified above.

A stateful LINQ call must satisfy the following, otherwise it is not supported (`UnsupportedLinqCall`):
+ Its chain is a sequence of `Where` and `Select` calls, in any order and in any number, on a source that is an array or a framework collection.
+ It is a query among `Any`, `All`, `Count`, `Contains`, `FirstOrDefault`, `Sum`, `MaxBy` and `Aggregate` with a seed, a materialization, or the source of a spread element. A stateful chain that is the collection of a `foreach` statement, or the source of `First` or `SequenceEqual`, is not supported.
+ Each stateful lambda has an expression body, or a block that contains only a `return` statement with a value, as a lambda that is not stateful.
+ It is not written in the condition of a `while`, `do` or `for` statement, whose hoisted statements are written twice (see the [Loop Conditions](#loop-conditions) section).

In a lambda converted to a `Func` type, or in a contract, where nothing can be hoisted, a stateful lambda is not supported (`LambdaWithState`), as specified in the [Lambda Expression](#lambda-expression) section.

The translation is:

```text
var <<sequence>>: seq<<<elementType>>> := <<source>>;
<<resultDeclaration>>
var <<index>>: int := 0;
while <<index>> < |<<sequence>>|
    invariant 0 <= <<index>> <= |<<sequence>>|
    <<resultInvariant>>
{
    var <<element>>: <<elementType>> := <<sequence>>[<<index>>];
    <<index>> := <<index>> + 1;
    <<stages>>
}
```

where *sequence*, *index* and *element* are temporary variables (see the [Temporary Variables](#temporary-variables) section), and *source* is the sequence of the source of the chain, `<<array>>[..]` or `<<collection>>.Elements()`. The value of the LINQ call is the temporary variable *result*, or `(<<result>> as int32)` for `Count`.

*stages* applies each `Where` and `Select` call of the chain, from the source, to the current element, then the query. A lambda is applied to an element by declaring its parameter as a local variable, `var <<#parameter>>: <<type>> := <<element>>;`, followed by the statements of the hoisted parts of its expression, translated as in a method body (see the [Call Hoisting](#call-hoisting) section): its calls are calls, with their contracts, and a call that can throw has the exception exit of the enclosing method, at the place where C# throws the exception. A `Func` value that is not a lambda is applied as a function, `<<function>>(<<element>>)`.
+ `Where(<<p>>)`: `if <<p>> { <<rest>> }`, where *rest* is the translation of the following stages, so that an element that doesn't satisfy *p* goes no further.
+ `Select(<<f>>)`: `var <<next>>: <<resultType>> := <<f>>;`, where *next* is a temporary variable, the element of the following stages.

The query, with *result* declared in *resultDeclaration*:

| C# | *resultDeclaration* | Last stage | *resultInvariant* |
| -- | ------------------- | ---------- | ----------------- |
| `Any()` | `var <<result>>: bool := false;` | `<<result>> := true; break;` | |
| `Any(<<p>>)` | `var <<result>>: bool := false;` | `if <<p>> { <<result>> := true; break; }` | |
| `All(<<p>>)` | `var <<result>>: bool := true;` | `if !<<p>> { <<result>> := false; break; }` | |
| `Count()` | `var <<result>>: int := 0;` | `<<result>> := <<result>> + 1;` | `invariant 0 <= <<result>> <= <<index>>` |
| `Count(<<p>>)` | `var <<result>>: int := 0;` | `if <<p>> { <<result>> := <<result>> + 1; }` | `invariant 0 <= <<result>> <= <<index>>` |
| `Contains(<<x>>)` | `var <<value>>: <<elementType>> := <<x>>; var <<result>>: bool := false;` | `if eq(<<element>>, <<value>>) { <<result>> := true; break; }` | |
| `FirstOrDefault()` | `var <<result>>: <<type>> := <<default>>;` | `<<result>> := <<element>>; break;` | |
| `FirstOrDefault(<<p>>)` | `var <<result>>: <<type>> := <<default>>;` | `if <<p>> { <<result>> := <<element>>; break; }` | |
| `Sum()` | `var <<result>>: seq<<<sumType>>> := [];` | `<<result>> := <<result>> + [<<element>>];` | |
| `Sum(<<f>>)` | `var <<result>>: seq<<<sumType>>> := [];` | `<<result>> := <<result>> + [<<f>>];` | |
| `MaxBy(<<f>>)` | `var <<result>>: seq<<<elementType>>> := [];` | `<<result>> := <<result>> + [<<element>>];` | |
| `Aggregate(<<seed>>, <<f>>)`, `Aggregate(<<seed>>, <<f>>, <<r>>)` | `var <<result>>: <<accumulateType>> := <<seed>>;` | `<<result>> := <<f>>;` | |
| A materialization, or a spread element | `var <<result>>: seq<<<elementType>>> := [];` | `<<result>> := <<result>> + [<<element>>];` | `invariant \|<<result>>\| <= <<index>>` |

*value* is a temporary variable, since C# evaluates *x* once, before the elements. *type*, *default* and *eq* are those of the queries above. For a materialization or a spread element, *result* is the sequence of the chain, used as specified in the [Spread Elements](#spread-elements) section.

`Sum` and `MaxBy` collect the values in *result*, and the value of the LINQ call is the translation of the query above with *result* as its sequence, `LinqSum<<suffix>>(<<result>>)` or the translation of `MaxBy`. *sumType* is `int32` or `int64`, the result type of `Sum`, and the selector of `Sum` is applied to the element as the lambda of `Select`. The key of `MaxBy` is applied after the loop, as a function: a key that is stateful is not supported (`UnsupportedLinqCall`). Since the loop has no invariant on the collected values, Dafny usually cannot prove the precondition of `Sum` after the loop.

For `Aggregate`, *accumulateType* is the type of the accumulator, *result* is the accumulator, and the function is applied as a lambda with two parameters, the first one declared with *result* and the second one with the element, or as a `Func` value, `(<<f>>)(<<result>>, <<element>>)`. The value of the call is *result*, or the result selector applied to it, `(<<r>>)(<<result>>)`, which must not be stateful (`UnsupportedLinqCall`). `Aggregate` without a seed, whose accumulator has no value before the first element, is not supported with a stateful lambda (`UnsupportedLinqCall`).

The following is informative:
+ C# evaluates a chain lazily: for `s.Where(p).Any(q)`, it calls *p* on the first element, then *q* on it if *p* is true, and so on, until *q* is true. The loop calls the lambdas in the same order and the same number of times, so that their effects are those of C#.
+ The sequence of the source is read once, before the loop, as for a `foreach` statement (see the [Foreach Statement](#foreach-statement) section). A lambda that modifies its source sees, in the translation, the elements that the source had before the loop: C# throws `InvalidOperationException` when a `List<T>` is modified while it is enumerated, and sees the change of a later element of an array.
+ The invariants bound the count and the length of the materialized sequence, so that Dafny can prove the conversion of the count to `int32`.
+ The loop has no other invariant: after it, Dafny knows the result, but not what the postconditions of the calls in the lambdas said about each element. For example, the elements of `names.Select(p => Weight(p)).ToArray()` are not known to satisfy the postcondition of `Weight`.

##### Sequence Parameters

A sequence parameter is a parameter of type `System.Collections.Generic.IEnumerable<T>`, as given by the semantic model, of a method or a constructor of a compilation of the list, including the receiver of an extension method, or the receiver of an extension block (see the [Extension Blocks](#extension-blocks) section). The method can be generated or unverified (see the [Generated Code](#generated-code) section). Its type cannot be `null`, and it cannot be a `ref`, `out`, `in` or `params` parameter. It is translated as a parameter of type `BoundedSeq<<<elementType>>>`, the subset type of the sequences whose length is less than 2<sup>31</sup> declared in the [CAWD framework](#cawd-framework), where *elementType* is the translation of `T` (see the [Types](#types) section): the sequence is evaluated once, at the call, rather than as the method enumerates it. The bound lets Dafny prove the conversion of the length to `int32`, as in `Count()`. At the call, Dafny proves it from the sequence of the argument, which holds for the `Elements` function of a collection and for the chains that don't add elements, `Select`, `Where`, `Skip`, `Take` and `Reverse`, but not necessarily for `Append` and `Concat`.

In the method, a sequence parameter is a source whose sequence is the parameter itself (see the [LINQ](#linq) section). It can be used only as the source of a chain, a query or a materialization, as the collection of a `foreach` statement (see the [Foreach Statement](#foreach-statement) section), and as the argument of another sequence parameter, including in a condition of the contract and in a lambda. A sequence value reads no mutable state, so that these uses satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section), and a pure method with a sequence parameter can be state-free (see the [Pure Methods](#pure-methods) section). Other uses, such as an assignment to the parameter, storing it in a field or a variable, returning it, or passing it to a parameter of another type, are not supported.

A sequence parameter is never `null`, so its null checks are accepted, and always succeed:
+ `<<parameter>> is null`, `<<parameter>> == null` and `null == <<parameter>>` are translated to `false`, and `<<parameter>> is not null`, `<<parameter>> != null` and `null != <<parameter>>` to `true`, in the code and in the conditions of the contract.
+ `<<parameter>> ?? <<value>>`, where *value* can be a throw expression, is translated as *parameter*, where a sequence parameter can be used. *value* is not translated.
+ `ArgumentNullException.ThrowIfNull(<<parameter>>);` and `if (<<parameter>> is null) throw <<exception>>;` give nothing, as for any parameter whose type cannot be `null`.

This is sound because no caller can give `null`: an argument that is the literal `null` or its default value is not supported, and the argument `<<collection>>!`, where the type of *collection* can be `null`, is translated to `<<collection>>.Elements()`, for which Dafny must prove that *collection* is not `null`.

At a call, the argument of a sequence parameter, or the receiver of a member of an extension block whose receiver is a sequence parameter, must be a source whose element type is `T`, without conversion of the elements, and that satisfies the rules of the computed expression of a lambda, where `this`, the parameters of the calling member and its local variables that never change are allowed as parameters are: a framework collection whose `Elements` function the framework manifest lists as reading no mutable state, such as an immutable collection, a chain on such a source whose arguments satisfy these rules, or a sequence parameter of the calling member. The argument is translated to the sequence of the source, and the implicit conversion of the source to `IEnumerable<T>` is not translated. Any method accepts these sources. A source that reads mutable state, such as an array or a `List<T>`, is supported if the method is read-only (see the [Read-Only Methods](#read-only-methods) section). For another method, it can be copied first to a local variable of an immutable collection type, such as `ImmutableArray<T> copy = [.. items];`.

The following is informative:
+ In C#, the method enumerates the argument while it runs, and can stop before the end, as `All` does at the first element that doesn't match. The translation computes all the elements before the call. Both give the same result under the rules above and those of read-only methods: the elements of the source cannot change during the call, and computing an element has no effect and cannot throw, since the lambdas of the chain read no mutable state (see the [Lambda Expression](#lambda-expression) section). The number of times C# calls these lambdas, and their order, cannot be observed.
+ Without these rules, the evaluation at the call would be unsound: a method that modifies an array while it enumerates its parameter would not see the change in a chain on that array, and a sequence produced without end, which C# can stop early, would have no translation (see the [Iterators and Lazy Sequences](#iterators-and-lazy-sequences) section).
+ Parameters of type `IEnumerable<T>?`, of the other enumeration interfaces, such as `IReadOnlyCollection<T>` or `IReadOnlyList<T>`, of lambdas, and of the members of the framework that take an `IEnumerable<T>`, such as `string.Join` or a constructor of `HashSet<T>`, are not sequence parameters, and are not supported. The exception is `List<T>.AddRange` (see the [Copied Sequences](#copied-sequences) section).

A sequence parameter can be captured by a primary constructor, a lambda converted to a closure type or a local function, which keep its sequence (see the [Primary Constructors](#primary-constructors), [Closures](#closures) and [Local Function Statement](#local-function-statement) sections). The elements are those at the call, which is the same as in C#, since the argument reads no mutable state: a method that captures a sequence parameter in this way is not read-only.

##### Read-Only Methods

A method is read-only if it cannot change a collection while it enumerates a sequence parameter. At a call of a read-only method, the argument of a sequence parameter can read mutable state:
+ It is an expression of an array type or of a framework collection, or a chain on such sources, whose element type is `T`, without conversion of the elements.
+ The lambdas of a chain satisfy the rules of the computed expression of a lambda (see the [Lambda Expression](#lambda-expression) section).
+ No argument evaluated after it contains a hoisted part or an assignment, which could replace or change the collection before the call. This includes the object initializer that follows the arguments of a constructor.

The argument is translated to its sequence at the time of the call, `<<collection>>.Elements()` or `ArrayElements(<<array>>)`. `ArrayElements` is a function of the [CAWD framework](#cawd-framework) with the value `<<array>>[..]` and the type `BoundedSeq<<<elementType>>>`, since the length of a Dafny array has no upper bound. It is also used for the arrays in the chain. If the type of the collection can be `null`, Dafny must prove that it is not. The method is translated as usual.

A call with such an argument reads mutable state: a lambda whose expression must read none cannot contain it, and a pure method that contains it is not state-free (see the [Pure Methods](#pure-methods) section). It can be used in a condition of a contract if the method is a pure method.

A pure method, or the pure getter of an extension block, is read-only. Another method or constructor is read-only if its code is in the compilations of the list, if it is not virtual, abstract, an override, the implementation of a method of an interface, `async`, generated or unverified, and if its body contains only the following:
+ Statements other than `lock`, `using`, `yield` and `await foreach`, and expressions whose operators are those of C#, of .NET or of a record.
+ Assignments to local variables, parameters, fields, and auto-properties that are not virtual. A `ref` local variable is not supported.
+ Assignments to the elements of an array or of a framework collection, and calls of their methods, through a local variable that the method created: its initializer and all the values assigned to it are the creation of an array or of a collection of the namespaces `System.Collections.Generic`, `System.Collections.Immutable` and `System.Collections.Concurrent`, a collection expression, `ToArray()`, `ToList()` or `null`. An array given to such a method, as in `list.CopyTo(array)`, must satisfy the same rule.
+ Calls of framework functions, LINQ methods, argument guards, `Debug.Assert`, and pure methods, and reads of pure getters.
+ Creations of the objects of .NET, and of objects of the compilations whose constructor is implicit or primary. The initializers of the fields and properties of the type, and those of its base classes, must satisfy the same rules.
+ Lambdas, which must satisfy the same rules, and method groups of pure methods and framework functions. An argument of a delegate type must be one of these.

The following also apply:
+ A member of .NET that can call `Equals`, `GetHashCode`, `CompareTo` or `ToString` is accepted only if it calls the methods of .NET, or those that C# generates for a record. This excludes a type parameter, an interface, and a class of the compilations that is not sealed or that declares one of these methods, for the keys of a dictionary, the elements of a set, methods such as `Contains` and `IndexOf`, the parts of an interpolated string and the operands of a string concatenation.
+ In all read-only methods, including pure methods, a lambda that uses a sequence parameter must be the argument of a LINQ call. Another lambda could enumerate the collection after the method returns. The same applies to the pure methods that receive the parameter. A primary constructor whose sequence parameter is used by the members of the type is not read-only.
+ If the type of a source is an interface, a class of the compilations or a collection of another namespace, such as `ReadOnlyCollection<T>`, its elements can depend on a field: the method must not assign fields or properties, except those of an object that it creates.

Otherwise, the argument is not supported (`UnsupportedLinqCall`), and the message gives the first part of the method that doesn't satisfy the rules, such as `KeepPositive calls Log(item)`.

The following is informative:
+ In C#, the method enumerates the collection while it runs. Since it cannot change the collection, nor run code that can, the elements that it reads are those at the time of the call.
+ This is decided by the translation, not proved by Dafny, for which any method can modify any object (see the [Frame](#frame) section). Any part of a method that is not in the list above makes it not read-only.
+ Adding a statement to a method, such as the call of another method, can make its callers unsupported.
+ A method that gives its sequence parameter to a method that is read-only but not pure is not read-only itself, since it calls a method that is not pure.

##### Copied Sequences

The method `AddRange` of `System.Collections.Generic.List<T>` reads all the elements of its argument before it returns. Its parameter is a copied sequence parameter, translated as a parameter of type `seq<<<elementType>>>`, and its argument is translated to the sequence of the elements of the argument at the time of the call. Unlike the argument of a sequence parameter (see the [Sequence Parameters](#sequence-parameters) section), it can read mutable state. It must be one of the following, and its implicit conversion to `IEnumerable<T>` is not translated:
+ An expression of an array type, a framework collection, a LINQ chain, or a sequence parameter of the calling member, translated to its sequence (see the [LINQ](#linq) section). The type of its elements must be `T`, or convert to `T` by a reference conversion to a base that it follows. The list itself is accepted: `list.AddRange(list)` adds a copy of its elements.
+ A collection expression, translated to `<<part1>> + ... + <<partN>>`, or to `[]` if it is empty, where the parts are those of the [Spread Elements](#spread-elements) section, with the same rules. No collection is created.

The literal `null` and any other argument, such as the result of an iterator, are not supported. If the type of the argument can be `null`, as in `list.AddRange(items!)`, Dafny must prove that it is not.

.NET evaluates a chain while it adds the elements, and throws `InvalidOperationException` if the chain enumerates the list that changes. The following rules apply to a chain:
+ A lambda of the chain that reads mutable state or has effects is not supported, since it could see the elements already added.
+ The sources of the chain are its first source and the arguments of `Concat`, through the nested chains. A source is known to be another object than the list if it is an array, reads no mutable state, is the result of a materialization or the creation of a list, is a `List<U>` where *U* and `T` contain no type parameter and differ by more than the names of tuple elements, or is another class or structure of the namespaces `System.Collections.Generic`, `System.Collections.Immutable` and `System.Collections.Concurrent`.
+ For any other source whose type is `List<T>` or a class derived from it, the argument is `(assert <<list>> != <<source>>; <<sequence>>)`, with an assertion for each such source, so that Dafny must prove that it is not the list. The call is not supported if the list or the chain contains a part that is hoisted (see the [Order of Evaluation](#order-of-evaluation) section), since they are written twice: the part can be assigned to a variable first.
+ Any other source, such as an `IReadOnlyList<T>` or a `ReadOnlyCollection<T>`, can be a view of the list, and is not supported.

The following is informative:
+ As for `Add`, the number of elements of the list is assumed to remain in the range of `int`.
+ As a call of any method, `AddRange` can modify every object for Dafny, which forgets the elements of the other lists and arrays (see the [Frame](#frame) section).

#### Patterns

A pattern is tested against a value, which is a temporary variable or a translated expression. Its translation is a *condition*, a Dafny expression of type `bool` that is true if the value matches the pattern, and *bindings*, the assignments of the pattern variables, which are written only where the condition is known to be true.

| Pattern | Condition for *value* | Bindings |
| ------- | --------------------- | -------- |
| A discard `_` | `true` | None |
| `var <<name>>` | `true` | `<<#name>> := <<value>>;` |
| A constant *c*, including `null` | The translation of `<<value>> == <<c>>`, as specified in the [Binary Operators](#binary-operators) section, or, for a nullable value type, `<<value>>.NoValue?` for `null` and `(<<value>>.HasValue? && (<<value>>.Value == <<c>>))` for another constant | None |
| A relational pattern `<<operator>> <<c>>`, with `<`, `<=`, `>` or `>=` | The translation of `<<value>> <<operator>> <<c>>`, or, for a nullable value type, `(<<value>>.HasValue? && <<comparison>>)`, where *comparison* is the translation of `<<value>>.Value <<operator>> <<c>>` | None |
| A type pattern `<<type>>`, or a declaration pattern `<<type>> <<name>>` | See below | `<<#name>> := <<converted>>;` for a declaration pattern |
| `not <<pattern>>` | `!(<<condition>>)` | None, since C# allows no variable there |
| `<<pattern1>> and <<pattern2>>` | `(<<condition1>> && <<condition2>>)` | The bindings of both |
| `<<pattern1>> or <<pattern2>>` | `(<<condition1>> \|\| <<condition2>>)` | None, since C# allows no variable there |
| `(<<pattern>>)` | The condition of *pattern* | The bindings of *pattern* |
| A property pattern `<<type>> { <<member1>>: <<pattern1>>, ... } <<name>>` | See below | See below |
| A positional pattern `<<type>>(<<pattern1>>, ..., <<patternN>>) <<name>>` | See below | See below |

`<<#name>>` is the hash of the pattern variable, with the `v_` prefix: a pattern variable is a local variable of the method (see the [Identifiers](#identifiers) section).

For a type pattern, *type* must be the type of *value*, a class, an interface, or the underlying type of a nullable value type, and *converted* is the value converted to *type*:
+ If *value* has a nullable value type whose underlying type is *type*, the condition is `<<value>>.HasValue?`, and *converted* is `<<value>>.Value`.
+ If *type* is the type of *value*, and that type cannot be `null`, such as `int` in `case int x when x < 0`, the condition is `true`, and *converted* is *value*.
+ If the type of *value* can be converted implicitly to *type* (see the [Expressions](#expressions) section), the condition is `<<value>> != null` if the type of *value* can be `null`, and `true` otherwise, and *converted* is *value*.
+ Otherwise, *type* must be a class or an interface that derives from the type of *value*, directly or indirectly. The condition is `(<<value>> != null && <<value>> is <<type>>)`, or `(<<value>> is <<type>>)` if the type of *value* cannot be `null`, since Dafny warns about a comparison with `null` that always gives the same result (see the [Binary Operators](#binary-operators) section), and *converted* is `(<<value>> as <<type>>)`, where *type* is translated without `?`.

For a property pattern, the condition is the condition of the type pattern `<<type>>` if *type* is written, or `<<value>> != null` if the type of *value* can be `null` and `true` otherwise, followed by `&&` and the condition of each *pattern*, tested against the corresponding member of *converted*. A member is a field, a property whose `get` accessor is a pure getter or a framework function, or a chain of them such as `Name.Length`, translated as specified in the [Field Access](#field-access) and [Property Access](#property-access) sections. The bindings are those of the sub-patterns, and `<<#name>> := <<converted>>;` if *name* is written. A positional pattern is translated in the same way, where the members are the elements of a tuple, or the positional properties of a record, including those it declares (see the [Redeclared Positional Properties](#redeclared-positional-properties) section), or of a readonly record structure, in order.

Since `&&` short-circuits, each part of a condition is evaluated only if the previous parts are true. Dafny uses this to check that `as` is applied to a value of the right type, and that a member is accessed on a value that is not `null`.

List patterns, such as `[1, .., 3]`, are not supported.

#### Is Pattern Expression

```text
<<expression>> is <<pattern>>
```

If *pattern* has no pattern variable, the translation result is the condition of *pattern*, tested against *expression*. It is an expression, translated in place, and it can be used in a condition of a contract.

If *pattern* has pattern variables, the expression is hoisted, with the following statements, and replaced by *test*:

```text
var <<#name1>>: <<type1>>;
...
var <<#nameN>>: <<typeN>>;
var <<test>>: bool := <<condition>>;
if <<test>>
{
    <<bindings>>
}
```

Here *test* is a temporary variable, and each `<<#name>>` is a pattern variable, declared without a value. As in C#, the variables are in scope in the enclosing block, after the statement that contains the expression, so that `if (!(x is Foo f)) return;` can be followed by a use of `f`. If *expression* is not a variable or a parameter, it is first evaluated into a temporary variable, which is then the tested value. An expression with pattern variables cannot be used in a condition of a contract, since nothing can be hoisted from it, and its hoisting under a condition follows the [Conditional Evaluation](#conditional-evaluation) section.

The following is informative. A pattern variable has no value when the pattern doesn't match. Dafny checks that every use of the variable is on a path where it is assigned, as C# does with its definite assignment rules.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the condition and of the declarations have the `is` keyword as their counterpart, except for the translated *expression* and constants. Each binding has the pattern variable as its counterpart.

#### Switch Expression

```text
<<value>> switch { <<pattern1>> when <<guard1>> => <<result1>>, ..., <<patternN>> when <<guardN>> => <<resultN>> }
```

Each `when <<guard>>` is optional. Each *result* is an expression, or a throw expression (see the [Throw Expression](#throw-expression) section).

If the last arm has the pattern `_` without a guard, and no arm has pattern variables, a guard or a result that contains a hoisted call or creation, or a throw expression, the translation result is the expression:

```text
(if <<condition1>> then <<result1>> else if <<condition2>> then <<result2>> ... else <<resultN>>)
```

Here each *condition* is the condition of the pattern of the arm, combined with `&&` and its guard if it has one, tested against *value*. *value* is written several times, which is equivalent to evaluating it once, since its calls and creations are hoisted.

Otherwise, the expression is hoisted. *value* is evaluated into a temporary variable, and the arms are tested as the sections of a `switch` statement (see the [Switch Statement](#switch-statement) section), where the statements of an arm assign *result* to a temporary variable of the type of the expression, which replaces the expression, or are the translation of the `throw` statement for a throw expression. If the last arm can fail to match, the last `else` part is `assert false;`: C# throws `SwitchExpressionException` when no arm matches, which is always an error, and Dafny must prove that it cannot happen.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation outside entities have the `switch` keyword as their counterpart, or the `=>` of an arm for the tokens of that arm.

#### Cast Expression

```text
(<<type>>)<<expression>>
```

Translation result:

```text
(<<expression>> as <<type>>)
```

*type* and the type of *expression* must each be an integer type, `char` or an enum. A cast from or to `float` or `double` is translated as specified in the [Floating Point](#floating-point) section, and a cast from or to `decimal` as specified in the [Decimal](#decimal) section. A cast from a nullable value type to its underlying type is translated as specified in the [Nullable Value Types](#nullable-value-types) section. Other casts are not supported. *type* is translated as specified in the [Types](#types) section. If both types have the same Dafny type, the translation result is *expression* alone.

The following is informative. Dafny checks that the converted value is in the range of *type*, and reports an error if it cannot prove it. In C#, a cast of a value out of range truncates it in an unchecked context, and throws `OverflowException` in a checked context. As for an overflow, the toolchain reports it in both contexts (see the [Types](#types) section), except in an `unchecked` expression, where the cast truncates as in C# (see the [Checked and Unchecked Expressions](#checked-and-unchecked-expressions) section). A cast of a constant, such as `unchecked((byte)300)`, is translated as a constant (see the [Constants](#constants) section), with the value computed by C#.

Counterparts (see the [Token Mapping](#token-mapping) section): the parentheses of the translation result have the whole C# expression as their counterpart, and `as` and *type* have the C# *type*.

#### As Operator

```text
<<expression>> as <<type>>
```

*type* must be a class or an interface, and *expression* must have a class or interface type. The type of the result is *type*, which can be `null`.

If the type of *expression* can be converted implicitly to *type* (see the [Expressions](#expressions) section), the translation result is *expression*, with that conversion.

Otherwise, *type* must be a class or an interface that derives from the type of *expression*, directly or indirectly, as for a type pattern (see the [Patterns](#patterns) section), and the translation result is:

```text
(if <<expression>> != null && <<expression>> is <<type>> then <<expression>> as <<type>> else null)
```

Here *type* is translated without `?`, and `<<expression>> != null &&` is not written if the type of *expression* cannot be `null`. *expression* is written several times, which is equivalent to evaluating it once, since its calls and creations are hoisted. The result is an expression, translated in place, which can be used in a condition of a contract.

Counterparts (see the [Token Mapping](#token-mapping) section): the tokens of the translation result outside the copies of *expression* have `as` as their counterpart, and the translated *type* has the C# *type*.

#### Typeof Expression

```text
typeof(<<type>>)
```

`System.Type` must be declared in the framework; otherwise the expression is not supported, as a use of a type without source (CAWD1002). The result has the type `System.Type`, and cannot be `null`. The translation is a call of one of two functions of the [CAWD framework](#cawd-framework), which have no body and return the trait of `System.Type`:
+ `TypeOf<T>()`, a function with a type parameter and no parameter. Since a function always gives the same result for the same arguments, two expressions `typeof` of the same type give the same object, as in C#, including when the type is a type parameter: `typeof(T)` in a generic method gives the same object as `typeof(int)` for the type argument `int`.
+ `TypeOfId(id: string)`, a function of a string. The framework also declares `TypeIdOf`, which gives back the string, so that two different strings give two different objects.

If *type* can be translated as specified in the [Types](#types) section, each type without source that it uses is resolved, as a type declared in the framework, an external type, or a type of another compilation of the list (see the [Translate](#translate-method) method), and neither *type* nor any of its type arguments or element types, at any depth, is `nint` or `nuint`, the translation result is:

```text
TypeOf<<<type>>>()
```

where *type* is translated as a type that cannot be `null`, whatever its nullable annotation, and its type arguments keep theirs.

Otherwise, if *type* has no type parameter, the translation result is:

```text
TypeOfId("<<id>>")
```

where *id* is the reference documentation comment ID of *type*, without the `T:` prefix, as given by `DocumentationCommentId.CreateReferenceId`, such as `System.IntPtr` for `nint` or `My.Box{System.IntPtr}` for `My.Box<nint>`. For an unbound generic type, such as `My.Box<>`, *id* is the documentation comment ID of its definition, without the `T:` prefix, such as ``My.Box`1``: the reference ID of an unbound type names its type parameters, as `My.Box{T}`, which is also the ID of `My.Box<T>` for a type named `T`.

Otherwise, *type* has a type parameter, and cannot be translated or contains `nint` or `nuint`, and the expression is not supported.

The tokens of the translation result have the whole C# expression as their counterpart. The call is an expression, as for a framework function (see the [Framework Function Call](#framework-function-call) section): it is not hoisted, it reads no mutable state, and it can be used in a condition of a contract and in a lambda.

The following is informative:
+ `nint` and `nuint` are translated to the Dafny types of another C# type: `int64` and `uint64`, the types of `long` and `ulong`, or `int32` and `uint32` with 32-bit native integers (see the [Types](#types) section). With `TypeOf`, Dafny could prove `typeof(nint) == typeof(long)`, which is false in C#. With `TypeOfId`, they have different IDs. The other C# types have Dafny types of their own, since their names are hashes of their documentation comment IDs.
+ The two functions are not related by any axiom: Dafny can prove neither that `TypeOf<int64>()` is `TypeOfId("System.Int64")` nor the reverse. An axiom that relates them would be unsound, since `TypeOf<int64>()` also stands for `nint`. The translation is therefore incomplete, but sound, for the expressions that it translates directly.
+ A type argument is translated without regard to its use in `typeof`. A generic method that uses `typeof(T)`, called once with `nint` and once with `long`, gives two objects that Dafny can prove equal, while they are different in C#. This is accepted, since the toolchain targets 64-bit platforms, where `nint` and `long` are the same size, and a program rarely compares these two types. With 32-bit native integers, the same applies to `nint` and `int`.
+ A reference documentation comment ID doesn't distinguish a nested type from a type of a namespace with the same full name: `My.Outer.Inner` is the ID of the nested type `Inner` of the class `My.Outer`, and of the type `Inner` of the namespace `My.Outer`. If both types are written with `TypeOfId`, Dafny can prove them equal. This requires both types to contain `nint` or `nuint`, or not to be translated, and is accepted.
+ The C# operators `==` and `!=` of `System.Type` are not framework functions, so two `Type` values are compared as references (see the [Binary Operators](#binary-operators) section), which is what these operators do in .NET for the types of the runtime.
+ The members of `System.Type` are those that the framework declares. `GetType()` is not supported, since it is not declared: it gives the type of the object at run time, which a translation of its static type cannot give.

### Floating Point

`float` and `double` are translated to the floating-point model of the framework, specified in the Floating Point section of the [CAWD Framework specification](CAWD-Framework-Specifications.md). A value is finite, an infinity or NaN, as a value of the datatype `FloatValue`, and the types `float32` and `float64` are subset types of it, restricted to the finite values that `float` and `double` represent. Negative zero is not represented: `-0.0` is `0.0`, and no supported operation shows the sign of a zero. The rounding of a finite result is opaque: Dafny knows only properties that are true of IEEE 754 rounding to nearest, ties to even, so that what it proves holds for the C# code. The verification is incomplete: some true properties cannot be proven, such as the exact value of a sum.

The following is informative. The model assumes the behavior of .NET on x64 and ARM64: each operation is performed in the precision of its type, and the JIT compiler doesn't contract a multiplication and an addition into a fused multiply-add.

#### Floating-Point Constants

An expression of type `float` or `double` that has a constant value, as given by the semantic model, is translated to that value (see the [Constants](#constants) section), including a constant of another numeric type that C# converts implicitly, such as `1` in `double d = 1;`. NaN and the infinities give `FloatValue.NaN`, `FloatValue.PosInf` and `FloatValue.NegInf`. A finite value *v* gives `Literal64(<<v>>, <<m>>, <<k>>)`, or `Literal32` for `float`, where *v* is written as its exact decimal value, and *m* and *k* are the integers such that *v* = *m* · 2<sup>*k*</sup>, with *m* odd, or `Literal64(0.0, 0, 0)` for zero, including negative zero. For example, `0.1` gives `Literal64(0.1000000000000000055511151231257827021181583404541015625, 3602879701896397, -55)`. Dafny checks the precondition of the literal function, which states that *v* = *m* · 2<sup>*k*</sup> and that *m* and *k* are in the range of the type.

C# computes constant expressions, such as `0.1 + 0.2`, with IEEE 754 arithmetic: the translation has the value of .NET at run time. `0.1 + 0.2 == 0.3` is the constant `false`.

The default value of `float` and `double` is `Literal32(0.0, 0, 0)` and `Literal64(0.0, 0, 0)` (see the [Fields](#fields) section).

#### Floating-Point Operators

The operators on `float` and `double` are translated to the functions of the model, with the suffix `64` for `double` and `32` for `float`:

| C# | Translation result |
| -- | ------------------ |
| `<<x>> + <<y>>`, `<<x>> - <<y>>`, `<<x>> * <<y>>` | `Add64(<<x>>, <<y>>)`, `Subtract64(<<x>>, <<y>>)`, `Multiply64(<<x>>, <<y>>)` |
| `<<x>> / <<y>>` | `Divide64(<<x>>, <<y>>)`, whose precondition excludes a division by zero |
| `-<<x>>` | `Negate64(<<x>>)` |
| `+<<x>>` | `<<x>>` |
| `<<x>> < <<y>>`, `<<x>> <= <<y>>`, `<<x>> > <<y>>`, `<<x>> >= <<y>>` | `FloatLess(<<x>>, <<y>>)`, `FloatLessOrEqual(<<x>>, <<y>>)`, `FloatGreater(<<x>>, <<y>>)`, `FloatGreaterOrEqual(<<x>>, <<y>>)` |
| `<<x>> == <<y>>`, `<<x>> != <<y>>` | `FloatEqual(<<x>>, <<y>>)`, `FloatNotEqual(<<x>>, <<y>>)`, the IEEE 754 equality, for which NaN is not equal to itself |

A finite sum, difference, product or quotient can overflow to an infinity: this is not a verification error. A division by zero is a verification error, as for integers: the model has no negative zero to give the sign of the infinity. The comparisons are false if an operand is NaN, except `!=`.

The compound assignments `+=`, `-=`, `*=` and `/=`, and the increments and decrements, are translated with the same functions: `x += y` assigns `Add64(<<x>>, <<y>>)`, and `x++` assigns `Add64(<<x>>, Literal64(1.0, 1, 0))`.

The `%` operator, and its compound assignment, are not supported (`FloatingPoint`). The operators on `float?` and `double?` are not supported (`FloatingPoint`).

`Equals`, `EqualityComparer<T>.Default`, the guards `ThrowIfEqual` and `ThrowIfNotEqual` (see the [Comparison Guards](#comparison-guards) section), the equality of records and structures with a `float` or `double` member, and the constant patterns, such as `x is 0.5` or `x is double.NaN`, compare with Dafny's `==` on `FloatValue`, for which NaN is equal to itself, as `Equals` specifies. The relational patterns, such as `x is > 0.5`, use the comparison functions.

#### Floating-Point Conversions

| Conversion | Translation result |
| ---------- | ------------------ |
| An integer type or `char` to `double`, implicit or explicit | `IntegerToFloat64(<<x>> as int)`, exact up to 2<sup>53</sup> in absolute value, rounded otherwise |
| An integer type or `char` to `float` | `IntegerToFloat32(<<x>> as int)`, exact up to 2<sup>24</sup> in absolute value |
| `float` to `double` | `Float32ToFloat64(<<x>>)`, exact |
| `double` to `float` | `Float64ToFloat32(<<x>>)`, rounded |
| `float` or `double` to an integer type or `char` | `(FloatTruncate(<<x>>) as <<type>>)`: the value truncated toward zero. Dafny reports an error if it cannot prove that *x* is finite and that the truncated value is in the range of *type* |
| The same, in an `unchecked` expression | `Saturate64_<<t>>(<<x>>)`, or `Saturate32_<<t>>` for a `float` operand, where *t* is the translated type: 0 for NaN, and the bounds of *t* for the infinities and the values out of its range, as .NET 9 and later. For the types of 8 and 16 bits and `char16`, the bounds of `int32`, then the low bits of the result |

As for the integer conversions, a conversion out of range is a verification error in a checked or unchecked context, unless the cast is written in an `unchecked` expression (see the [Checked and Unchecked Expressions](#checked-and-unchecked-expressions) section). A cast between `float` or `double` and an enum is not supported (`UnsupportedCast`).

#### Floating-Point Members

The framework declares the following members as framework functions that read no mutable state: `IsNaN`, `IsFinite`, `IsInfinity`, `IsPositiveInfinity`, `IsNegativeInfinity`, `IsNormal`, `IsSubnormal`, `Equals` and `CompareTo` of `float` and `double`, and the methods of `System.Math` that take `float` or `double`, and of `System.MathF`, except `Atan2`, `CopySign`, `Pow`, `ReciprocalEstimate` and `ReciprocalSqrtEstimate`, which are declared as methods since their result depends on the sign of zero, and so cannot be called in a condition. Their contracts are specified in the Math section of the [CAWD Framework specification](CAWD-Framework-Specifications.md). The static members of `float` and `double` are called on `FloatValue`, which declares them, and those of `Math` and `MathF` as for any static class of the framework. The precondition of `Sign` excludes NaN, for which .NET throws `ArithmeticException`.

The other members of these types are not declared, and their use is not supported, as for any member that the framework doesn't declare. This excludes in particular `double.IsNegative` and `BitConverter`, which show the sign of a zero, and `ToString`, `Parse` and the other formatting and parsing members.

### Decimal

`decimal` is translated to `decimal128`, a newtype of the framework based on `real`, restricted to the values that `decimal` represents: *m* / 10<sup>*s*</sup> with \|*m*\| < 2<sup>96</sup> and 0 ≤ *s* ≤ 28. It is specified in the Decimal section of the [CAWD Framework specification](CAWD-Framework-Specifications.md). Trailing zeros and negative zero are not represented: `1.0m` and `1.00m` have the same translation, and no supported operation shows the difference.

The rounding of a result is opaque, as for [floating point](#floating-point), but Dafny knows two properties that `float` and `double` don't have:
+ A sum or a difference of values with at most *s* decimals has at most *s* decimals, and is exact unless it needs more than 96 bits. For example, a sum of amounts in cents is exact.
+ `decimal.Round(x, s)` is exact, and is equal to *x* if and only if *x* has at most *s* decimals. A contract states that an amount is in cents with the condition `decimal.Round(amount, 2) == amount`.

The following is informative. A product or a quotient is only known to be close to the exact result, with the right sign, and on the same side of each operand as the exact result. The number of decimals of a product is not known: round it, as in `decimal.Round(price * 0.19m, 2)`. The operands of a sum or a product must have a limit, given by a precondition or an invariant, since Dafny otherwise reports a possible overflow. A division by a value known to be at least 1 cannot overflow. In a postcondition, `result` must also be bounded before it is used in an operation, as in `result <= 2000000 && result - x == y`.

#### Decimal Constants

An expression of type `decimal` that has a constant value, as given by the semantic model, is translated to `LiteralDecimal(<<v>>, <<s>>)`, where *v* is the exact value and *s* its number of decimals, both without trailing zeros. This includes a constant of an integer type or of `char` that C# converts implicitly, and constants such as `decimal.MaxValue`. For example, `0.10m` gives `LiteralDecimal(0.1, 1)`, and `1` gives `LiteralDecimal(1.0, 0)`. Zero, including negative zero, is `LiteralDecimal(0.0, 0)`, which is also the default value of `decimal` (see the [Fields](#fields) section). Dafny checks the precondition of the function, which states that *v* is a value of `decimal` with at most *s* decimals.

#### Decimal Operators

| C# | Translation result |
| -- | ------------------ |
| `<<x>> + <<y>>`, `<<x>> - <<y>>`, `<<x>> * <<y>>` | `AddDecimal(<<x>>, <<y>>)`, `SubtractDecimal(<<x>>, <<y>>)`, `MultiplyDecimal(<<x>>, <<y>>)` |
| `<<x>> / <<y>>` | `DivideDecimal(<<x>>, <<y>>)`, whose precondition excludes a division by zero |
| `-<<x>>` | `NegateDecimal(<<x>>)` |
| `+<<x>>` | `<<x>>` |
| `<<x>> < <<y>>`, and `<=`, `>`, `>=`, `==`, `!=` | The same operator of Dafny |

.NET throws `OverflowException` for a result out of range, in a checked or unchecked context: the precondition of the first four functions excludes it, so that Dafny reports an overflow that it cannot exclude.

The compound assignments `+=`, `-=`, `*=` and `/=`, and the increments and decrements, are translated with the same functions: `x++` assigns `AddDecimal(<<x>>, LiteralDecimal(1.0, 0))`. The operators on `decimal?` are translated as those of the integer types (see the [Nullable Value Types](#nullable-value-types) section), with the same functions.

The `%` operator, and its compound assignment, are not supported (`DecimalType`): .NET throws `OverflowException` for some operands whose exact remainder is a `decimal`.

#### Decimal Conversions

| Conversion | Translation result |
| ---------- | ------------------ |
| An integer type or `char` to `decimal`, implicit or explicit | `DecimalOfInteger(<<x>> as int)`, exact |
| `decimal` to an integer type or `char` | `(DecimalTruncate(<<x>>) as <<type>>)`: the value truncated toward zero |

.NET throws `OverflowException` for a value out of the range of *type*, even in an `unchecked` expression: Dafny reports an error if it cannot exclude it, and an `unchecked` expression doesn't change the translation. A cast between `decimal` and `float`, `double` or an enum is not supported (`DecimalType`).

#### Decimal Members

The framework declares the following members as framework functions that read no mutable state:
+ `Round` of `decimal` and `System.Math`, with or without a number of decimals, which must be from 0 to 28, and with or without a `MidpointRounding`, which must be `ToEven` or `AwayFromZero`: the precondition of the function excludes the other modes. The default is `ToEven`, as in .NET.
+ `Floor`, `Ceiling` and `Truncate` of `decimal` and `System.Math`.
+ `Abs`, `Min`, `Max` and `Sign` of `System.Math`, for the overloads that take `decimal`.
+ `Equals(decimal)`, `CompareTo(decimal)`, `Add`, `Subtract`, `Multiply`, `Divide` and `Negate` of `decimal`.

The other members are not declared, and their use is not supported. This excludes in particular `ToString`, `GetBits`, `Scale`, `GetHashCode` and `IsNegative`, some of which show the trailing zeros or the sign of a zero, `Parse` and `Remainder`.

### Exact Rationals

`MpirDotNet.mpq_t` and `MpirDotNet.mpz_t`, the exact rational and integer types of the `MpfrDotNet` assembly of the `dlebansais.MpfrDotNet` package, are translated to the newtypes `rational` and `integer` of the framework, declared as `newtype rational = real` and `newtype integer = int`, with fixed names, as `int32` is for `int` (see the Exact Rationals section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). Their arithmetic is exact, so Dafny reasons on the values that the code computes: there is no rounding, except in the conversions to `float` and `double`, and no overflow.

An instance of these types is a reference to a native value. In the subset of their API that the framework declares, an instance is created with its value and never modified: every operator returns a new instance, and the other members read a value. Within this subset, two references to the same instance cannot be told apart from two instances with the same value, so an instance is modeled by its value. A use of a member that modifies an instance, or that depends on its identity, is not supported (see the [Exact Rational Members](#exact-rational-members) section).

The two types are recognized by their documentation comment IDs, `T:MpirDotNet.mpq_t` and `T:MpirDotNet.mpz_t`, when their assembly is named `MpfrDotNet`. A type of another assembly with the same documentation comment ID is not recognized. The declarations of the framework are valid only for the versions of the assembly that the `ExternalAssemblies` of the framework manifest list for it (see the [CAWD Framework](#cawd-framework) section). A use of these types when the compilation references a version of `MpfrDotNet` that is not listed is not supported (`ExternalAssemblyVersion`): its members could behave differently, as those of version 1.1.0, whose constructors don't canonicalize the values.

#### Exact Rational Types

| C# type | Dafny type |
| ------- | ---------- |
| `mpq_t`, not annotated as nullable | `rational` |
| `mpz_t`, not annotated as nullable | `integer` |
| `mpq_t?`, or `mpq_t` in a nullable-disabled context | `Nullable<rational>` |
| `mpz_t?`, or `mpz_t` in a nullable-disabled context | `Nullable<integer>` |

These reference types of C# are value types in Dafny: a type that can be `null`, as specified for a class in the [Types](#types) section, is translated with the `Nullable` datatype of the nullable value types (see the [Nullable Value Types](#nullable-value-types) section). The same rule applies to a type argument, so that `List<mpq_t>` is a list of `rational` values, and `List<mpq_t?>` a list of `Nullable<rational>` values. As for any type argument, these two types differ in Dafny, and a conversion between them is not supported (`NullableAnnotationConversion`).

C# has no conversion between `mpq_t` and `mpq_t?`, while their Dafny types differ. The form of a value of these types is given by the declared type of what it reads: a variable, a parameter, a field, a property, an array element, or the return type of a method, an operator or a conversion. A creation has the form `rational` or `integer`, and `null` the form `Nullable`. The form of a value is converted to the form of the place where it is stored, passed or used: the declared type of the variable, the parameter, the field, the property or the return value, the parameter of the operator or the conversion, and, for the receiver of a member, the form `rational` or `integer`:

| From | To | Translation result |
| ---- | -- | ------------------ |
| `rational` | `Nullable<rational>` | `HasValue(<<value>>)` |
| `Nullable<rational>` | `rational` | `<<value>>.Value` |

The same applies to `integer`. Dafny reports an error if it cannot prove that `<<value>>.Value` is applied to a `HasValue` value, where C# throws `NullReferenceException` for a member access or an operator, which pass the reference to native code. The null-forgiving operator `!` has no translation of its own: `y!` is the value of `y`, converted to the form of where it is used, so that a value that can be `null` is checked where it is used without being tested. This is stricter than C#, which also allows the conversion of a `null` that is never dereferenced.

| C# | Translation result |
| -- | ------------------ |
| `null`, or `default`, converted to `mpq_t?` | `NoValue` |
| `<<x>> is null` | `<<x>>.NoValue?`, if *x* can be `null` |
| `<<x>> is not null` | `!(<<x>>.NoValue?)`, if *x* can be `null` |
| `<<x>> is mpq_t <<v>>` | `<<x>>.HasValue?`, with `<<v>> := <<x>>.Value` as the binding of the pattern variable, or `true` and `<<v>> := <<x>>` if *x* cannot be `null` |
| `<<x>> ?? <<y>>`, with *y* that cannot be `null` | `(if <<x>>.HasValue? then <<x>>.Value else <<y>>)` |
| `<<x>> ?? <<y>>`, with *y* that can be `null` | `(if <<x>>.HasValue? then <<x>> else <<y>>)` |
| `<<x>>?.<<member>>` | `(if <<x>>.HasValue? then <<access>> else NoValue)`, where *access* is the member access applied to `<<x>>.Value`, converted to `Nullable` if needed |
| `ArgumentNullException.ThrowIfNull(<<x>>)` | `assert <<x>>.HasValue?` |

The other rules of the comparisons with `null`, of the null-coalescing operator and of the argument guards apply as for a class: for example, `<<x>> is null` is `false` in a condition of a contract if *x* cannot be `null`, and `ArgumentNullException.ThrowIfNull(<<x>>)` has no translation in this case (see the [Argument Guards](#argument-guards) section). `<<x>> == null` doesn't compile for `mpq_t`, since C# finds it ambiguous between the `==` operators with an `mpq_t?` and with an `mpz_t?` on the right. The default value of `mpq_t?` and `mpz_t?` is `NoValue`, and `mpq_t` and `mpz_t`, not annotated as nullable, have no default value (see the [Fields](#fields) section).

#### Exact Rational Operators

The operators and the conversions of `mpq_t` and `mpz_t` are user-defined operators that the framework declares as framework functions that read no mutable state. As for the other operators of framework types (see the [Binary Operators](#binary-operators) section), an operator is translated to a call of the static function of the overload that the semantic model gives: `<<x>> + <<y>>` on `mpq_t` is translated to `rational.<<#op_Addition>>(<<x>>, <<y>>)`, and `<<z>> * 2` on `mpz_t` to `integer.<<#op_Multiply>>(<<z>>, 2)`, with the overload for `mpz_t` and `long`. The operands are converted to the forms of the parameters of the operator: the comparisons and the equality take `mpq_t?` and `mpz_t?` operands, so that `<<x>> < <<y>>` is translated to `rational.<<#op_LessThan>>(HasValue(<<x>>), HasValue(<<y>>))` if neither *x* nor *y* can be `null`. These functions follow the order of MpfrDotNet, in which `null` is before any value, and compare an operand of type `double` or `float` with its exact value. `==` and `!=` are the value equality of `op_Equality` and `op_Inequality`, never a reference equality.

| C# | Translation result |
| -- | ------------------ |
| `<<x>> <<operator>> <<y>>`, `<<operator>><<x>>` | `<<#type>>.<<#operator>>(<<x>>, <<y>>)`, `<<#type>>.<<#operator>>(<<x>>)` |
| `<<target>> <<operator>>= <<y>>` | `<<target>> := <<#type>>.<<#operator>>(<<target>>, <<y>>);` |
| `<<target>>++`, `<<target>>--`, on `mpz_t` | `<<target>> := integer.<<#op_Increment>>(<<target>>);`, or with `<<#op_Decrement>>` |

Here *type* is `rational` or `integer`, the type that declares the operator. In a compound assignment and an increment, the target is read in the form of the first parameter of the operator, `<<target>>.Value` if the target can be `null`, and the result is converted to the form of the target. The preconditions of the functions are checked by Dafny: for example, the divisor of `/` on `mpq_t` must not be zero, where MpfrDotNet throws `DivideByZeroException`.

#### Exact Rational Creations and Conversions

A constructor of `mpq_t` or `mpz_t` that the framework declares is a static function of the newtype, as the constructor of `string` from a `char` and a count (see the [Creation](#creation) section): `new mpq_t(1, 100UL)`, and the target-typed `new(1, 100UL)`, are translated to `rational.<<#ctor>>(1, 100)`. The obsolete overloads with a `canonicalize` parameter, whose use C# reports with a warning, are translated in the same way: the model ignores the parameter, since every value of MpfrDotNet 1.1.1 is canonical. The implicit and explicit conversions are user-defined conversions, translated to calls of the functions of `op_Implicit` and `op_Explicit`, such as `rational.<<#op_Implicit>>(<<l>>)` for a `long` converted to `mpq_t`.

A constant argument of type `double` or `float` is translated to its exact value (see the [Floating-Point Constants](#floating-point-constants) section), so that a precondition that requires a finite value, as in the conversion of a `double` to `mpq_t`, is proven. The conversion from `double` is exact, but the `double` is not the decimal number written in the code: `mpq_t rate = 0.03;` is 0.0299999999999999988897769753748….

A creation and a conversion of these types are expressions, which are not hoisted: they can be used in contracts, in pure methods, which they don't make impure, and in lambdas, since they read no mutable state.

#### Exact Rational Constant Strings

A constructor from a string, `new mpq_t(<<text>>)`, `new mpq_t(<<text>>, <<base>>)` and their obsolete overloads with a `canonicalize` parameter, `new mpz_t(<<text>>)` and `new mpz_t(<<text>>, <<base>>)`, is supported only with a constant *text* and a constant *base*. The translation library parses the text, and the creation is translated to its exact value: `(<<n>> as integer)` for `mpz_t`, and for `mpq_t`, after canonicalization, `(<<n>>.0 as rational)` if the denominator is 1, or `((<<n>>.0 / <<d>>.0) as rational)` otherwise, where *n* and *d* are written in decimal. The default base is 10.

The library supports the following subset of the rules of `mpz_set_str` and `mpq_set_str`, on which GMP and MPIR agree:
+ A number is an optional `-`, followed by at least one digit of the base. The digits are `0` to `9`, then the letters `a` to `z`, or `A` to `Z`, for the values 10 to 35.
+ The base is 0, or from 2 to 36. With the base 0, the base of each number is given by its prefix: `0x` or `0X` for 16, `0` for 8, and none for 10.
+ The text of an `mpq_t` is a number, or a number followed by `/` and a denominator, a number without sign that is not zero.

Another text is not supported (`RationalMember`), and the message gives the reason: a sign other than a leading `-`, such as `+` or a sign in a denominator, white space, which GMP and MPIR ignore, the prefix `0b` of the base 0, a prefix without digit, a base from 37 to 62, whose letters depend on their case, another base, a zero denominator, or a character that is not a digit of the base. A text or a base that is not a constant is not supported (`RationalMember`).

#### Exact Rational Members

The members of `mpq_t` and `mpz_t` that the framework declares are framework functions that read no mutable state (see the [Framework Function Call](#framework-function-call) section): `Sign`, `Abs`, `Inverse`, `Equals` with an argument of the same type, `IsEqualTo`, `CompareTo` with a numeric argument, an `mpq_t` or an `mpz_t`, `GetNumerator` and `GetDenominator` of `mpq_t`, `Quotient` and `Remainder` of `mpz_t`, and the static properties `Zero`, `One`, `Two`, `Three`, `Ten`, `NegativeOne`, `NegativeTwo`, `NegativeThree` and `NegativeTen` of `mpz_t`. They are called on the value, in the form `rational` or `integer`, and the static ones on the newtype, as `integer.<<#get_Ten>>()`. They can be used in contracts, invariants, pure methods and lambdas.

`Quotient` and `Remainder` require the rounding `Rounding.TowardNegativeInfinity`, which must be written, since the default rounding, `Rounding.TowardZero`, is not supported, and a positive divisor. With them, the floor of a rational *x* is written `x.GetNumerator().Quotient(x.GetDenominator(), Rounding.TowardNegativeInfinity)`, which Dafny can reason on, since the model states that this floor division is the floor of the value, so that the floor *f* of *x* is such that *f* <= *x* < *f* + 1, and which is the value itself for an integer value, whose denominator is 1. The following is informative: Dafny may need an intermediate assertion, written with `Debug.Assert` (see the [Assertions](#assertions) section), to prove that the sum of two values whose product by an integer is an integer has the same property, such as `Debug.Assert((a + b) * n == Floor(a * n) + Floor(b * n))`.

A member that the framework doesn't declare is not supported (`RationalMember`), and the message names it, with an alternative where there is one: `/` and `%` on `mpz_t`, which truncate the quotient toward zero, while Dafny uses the Euclidean division, have the alternatives `Quotient` and `Remainder` with `Rounding.TowardNegativeInfinity` and a positive divisor, and the shifts the multiplication or the division by a power of two. This includes the members that modify an instance, such as `SetNumerator`, `SetDenominator`, `Canonicalize` and `Swap`, `Clone`, `ToString`, the members of `IConvertible`, `Equals(object)`, `CompareTo(object)`, `GetHashCode`, the constructors from an `mpf_t`, a `bitcount_t` or a byte array, and the number-theoretic members of `mpz_t`. A conversion to `object` or to an interface is not supported, as for any type that the framework declares without bases.

#### Exact Rational Disposal

`mpq_t` and `mpz_t` implement `IDisposable`. An instance is modeled by its value, which remains available after its disposal:
+ A call of `Dispose()` on these types, as an expression statement, has no translation, unless its receiver contains a hoisted part, which is evaluated with `var _ := <<receiver>>;`.
+ A `using` declaration or statement whose resource has one of these types is translated without the `try` statement and the disposal of the [Using Statement](#using-statement) section: a declaration is translated as a local variable declaration, followed by the rest of the block, and `using (<<resource>>) <<body>>` is translated to the body, in a block, preceded by the evaluation of *resource* into a temporary variable if it contains a hoisted part.

The following is informative. This is a trusted assumption: the code must not use an instance after its disposal, which the translation doesn't check. MpfrDotNet throws `ObjectDisposedException` in this case, and its finalizers release the native memory of the temporaries that an expression creates.

## Future Features

This section lists C# features that are not supported in this version of the specification, and that are planned to be supported when the conditions given for each are met. Until then, as for any unsupported feature, the translation of code that uses them fails with `TranslationStatus.Unsupported`.

### Native Floating Point

`float` and `double` are translated to a model of the framework, in which the rounding of a result is opaque (see the [Floating Point](#floating-point) section). The `fp32` and `fp64` types of Dafny, which represent IEEE 754 binary32 and binary64 numbers, are under development. When a released version of Dafny supports them soundly, the framework can define `float32` and `float64` with them and implement its functions with the native operations: the translation, which uses only the functions of the model, changes little, and the verification becomes complete for the supported operations.

### Arrays Filled With a Value

C# has no syntax to create an array whose elements all have a given value, other than listing the elements. With an element type that cannot be `null`, `new Foo[n]` is reported by Dafny (see the [Array Creation](#array-creation) section). The usual one-statement alternative is `Enumerable.Repeat(<<value>>, <<count>>).ToArray()`, which .NET optimizes into a single allocation filled with `Array.Fill`.

A future version of the translation library will recognize this expression, when both calls are those of `System.Linq.Enumerable`, and translate it without LINQ, to the statements:

```text
var <<temporary>>: <<elementType>> := <<value>>;
var <<array>>: array<<<elementType>>> := new <<elementType>>[<<count>>](_ => <<temporary>>);
```

The expression is then replaced by `<<array>>`. Dafny accepts a creation with an initializer function whatever the element type, and knows that all the elements are equal to *value*. This is not implemented in this version: the expression is not supported, since `Repeat` is not one of the LINQ methods of the [LINQ](#linq) section.

### Iterators and Lazy Sequences

Methods that use `yield`, and values of type `IEnumerable<T>` and the other enumeration interfaces, are not supported (see the [Foreach Statement](#foreach-statement) and [LINQ](#linq) sections). In C#, the elements of such a sequence are produced on demand, while the code that consumes them runs, and the sequence can be infinite. Translating an iterator to a method that builds all its elements first would be unsound when the consumer modifies the state that the iterator reads, or stops early on an infinite sequence. The exception is a sequence parameter, whose argument is restricted to sources for which building the elements first gives the same result (see the [Sequence Parameters](#sequence-parameters) section).

A future version will need a model of enumeration: for example, an iterator translated to a Dafny `iterator` or to a class with a state and a `MoveNext` method, and a `foreach` statement over an interface translated to calls of these methods, with a `decreases` clause for termination. LINQ chains stored as `IEnumerable<T>` values would then be supported in the same way.

### Events and Delegate Variance

Events, the variance of the type parameters of a delegate type, and the delegate types of external assemblies are not supported (see the [Delegate Types](#delegate-types) section). A future version can translate an event as a field of a closure type with `add` and `remove` methods, and a delegate type of an external assembly as an external type.

### More .NET Types

The framework declares a first wave of .NET types (see the Requirements of the Translation Library section of the [CAWD Framework specification](CAWD-Framework-Specifications.md)). The following types are used by the C#V projects, and are not declared yet, which leaves them as external types if the contract catalog knows their assembly, with the limited support of an external type, or unsupported for the ref structs (see the [External Types](#external-types) section):
+ `System.Xml.Linq.XElement` and `XAttribute`, whose members often return `IEnumerable<T>` values (see the [Iterators and Lazy Sequences](#iterators-and-lazy-sequences) section).
+ `System.IO.Stream`, `File` and `Path`, and `System.Text.Json.Utf8JsonReader`, for input and output.

### More Interpolation Holes

A hole of an interpolated string must have the type `string`, `char` or an integer type, without alignment and format (see the [Interpolated Strings](#interpolated-strings) section). A future version can support holes of type `bool`, of enum types and of floating-point types, converted to strings with functions of the framework, and alignments and formats, with functions that apply them. It can then support `string.Create(IFormatProvider?, ref DefaultInterpolatedStringHandler)`, which formats the holes with the culture of the provider, such as `string.Create(Culture, $"{Name} found {Count} time(s).")`.

### More LINQ Methods

`OrderBy`, `ThenBy`, `GroupBy`, `SelectMany`, `Min`, `Max`, `MinBy`, and `Sum` and `MaxBy` on types other than `int` and `long`, are not supported (see the [LINQ](#linq) section). Each needs a function of the framework with a specification of its own: the sort of `OrderBy` and `ThenBy` is stable and uses a comparer, `GroupBy` gives groups in the order of their first element, `SelectMany` concatenates sequences, and `Min` and `Max` throw on an empty sequence of a value type, as `MaxBy` does.

### Precise Frames and Mutable Invariants

Every method of the translation has a frame clause that allows it to modify any object (see the [Frame](#frame) section). After a call, Dafny therefore knows nothing of the fields that are not `const`, of any object. This is sound, but it prevents the verification of properties of mutable state across calls, such as a postcondition on a field that a later call may have modified.

Invariants don't have this problem if they read only state that never changes after construction, since a call cannot modify a `const` field, or state that only the code of their assembly can write, since the members that write it prove them before each call (see the [Invariants Over Mutable State](#invariants-over-mutable-state) section). Other invariants, which read the state of another object, or state that other code can write, need, in this order:
1. Precise frames: each method states, or the translation infers, the objects it may modify, as a new kind of contract supported by the C#V Analyzer, the data model and the contract catalog for .NET methods, the framework, and this specification. Inference is possible within a compilation, but virtual and interface calls make it coarse, so a documentation tag such as `<modifies>` is likely needed.
2. Ownership: an invariant that reads the state of another object, such as the number of elements of a `List<T>` field, holds only if no other code modifies that object. Dafny represents this with dynamic frames, a ghost set of the objects that an instance owns, and C# gives no ownership information: it needs annotations or a convention, such as owning the objects referenced by `private readonly` fields.
3. The invariant protocol: a `Valid()` predicate that reads the owned objects, required and ensured by the public members of the class, and ensured by its constructors, with rules for re-entrancy, inheritance, and public mutable fields, which an invariant must not read.

The supported invariants are then particular cases, which own no other object.

## Features Left Out

This section lists C# features that are not supported, and that are not planned to be supported in the foreseeable future, because they cannot be translated in a way that allows a meaningful verification. As for any unsupported feature, the translation of code that uses them fails with `TranslationStatus.Unsupported`.

### Shared State Between Threads

`volatile` fields (see the [Fields](#fields) section) and the methods of the `System.Threading.Interlocked` class are not supported, and the `Interlocked` class is not to be declared in the CAWD framework.

Both exist only to share state with other threads while the code runs: a `volatile` field can be modified by another thread at any time, and an `Interlocked` operation is atomic with respect to other threads. This cannot be verified with Dafny, which assumes that nothing else modifies the state of the program while a method runs, between any two statements, and not only at the calls whose frame allows other code to run (see the [Asynchronous Code](#asynchronous-code) section). The `lock` statement is supported, since the code it protects runs without interference from the threads that use the same lock (see the [Lock Statement](#lock-statement) section).

## Unsupported Feature Codes

This section lists the members of the `UnsupportedCode` enum (see the [UnsupportedCode Enum](#unsupportedcode-enum) section). Each unsupported case of this specification is reported with the code of the feature it belongs to. The codes are grouped in ranges by area: 1000 for type declarations and identifiers, 2000 for members, 3000 for types and conversions, 4000 for statements, 5000 for expressions, and 6000 for contracts and the features left out. A case that matches no specific code is reported with the general code of its area: `UnsupportedModifier`, `UnsupportedAttribute`, `UnsupportedMemberKind`, `UnsupportedType`, `UnsupportedStatement` or `UnsupportedExpression`.

A code marked *Obsolete* is no longer used: the feature is supported since the version given. The `LocalConstant` and `CheckedExpression` codes are obsolete since version 1.0 of this specification, in which local constants and `checked` and `unchecked` expressions became supported before the codes were first released.

### Short Summary

This section is informative only. It lists the unsupported features of the tables below in a few words each, without their details and exceptions.

[Type declarations and identifiers](#type-declarations-and-identifiers):
+ Most ref struct types
+ Types unknown to the compilation, the framework and the contract catalog
+ Unlisted modifiers and attributes
+ Identifier hash collisions
+ Methods that override or implement several root methods
+ The same generic base twice, conflicting inherited signatures
+ Interface members other than methods and properties, static interface members, default interface methods
+ Partial methods
+ Most framework base classes, external and generated base classes
+ Mutable structures, structures that implement interfaces
+ Record inheritance, abstract records, custom record equality, record fields without equality
+ Top-level statements
+ Union types

[Members](#members):
+ Explicit interface implementations, method hiding
+ Methods without body that are not abstract, such as `extern` methods
+ Readonly fields assigned outside phase one or twice, fields not initialized in phase one
+ Static fields without initializer, static fields in generic classes
+ Indexer declarations
+ Properties that mix accessors with and without body, initializers on properties that are not auto-properties
+ Most `init` accessors with a body
+ Pure getters that are not pure-eligible
+ Assigned primary constructor parameters
+ Some parameter modifiers, assigned parameters
+ Local functions that capture what they cannot
+ Most method group conversions
+ User-defined operators and conversions
+ Events
+ Finalizers
+ `ref` returns and `ref` locals
+ Extension operators, virtual extension members, `ref` receivers

[Types and conversions](#types-and-conversions):
+ `object`, `dynamic` and other unlisted types
+ Some `float`, `double` and `decimal` operations, such as `%`
+ Pointers and function pointers
+ Most `T?` type parameters
+ Conversions that change only nullable annotations
+ Variance and array covariance
+ Conversions of `string`, arrays and structures to other types, boxing, except the conversion of `ImmutableArray<T>` to `IReadOnlyList<T>` or `IReadOnlyCollection<T>`
+ Multidimensional arrays, array members other than `Length`, `new T[n]`
+ Tuples of fewer than 2 or more than 7 elements, assignment of tuple elements
+ Most generic constraints, constraints with bases
+ Nullable `Func` types
+ Most delegate types, expression trees
+ Default values of structures with fields without default value
+ Most members of `mpq_t` and `mpz_t`
+ Unlisted versions of external assemblies

[Statements](#statements-1):
+ `goto`, labels, `checked` and `unchecked` blocks, `unsafe` and `fixed`
+ `goto case` and `goto default`
+ `continue` in a `for` loop or with a hoisted loop condition
+ `break` and `continue` that leave a `try` statement with a `finally` block
+ Exception filters that can throw
+ `foreach` over unsupported collections such as `IEnumerable<T>`, or with an explicit conversion
+ `switch` sections with several labels and pattern variables
+ Unsupported `using` resources and `lock` types
+ Some assignment targets
+ Most `ref` and `out` arguments that are not local variables, duplicate `ref` arguments, `ref` arguments in a `try` block
+ Aliased `in` arguments
+ Iterators (`yield`)
+ Assertions with calls in the condition
+ Unlisted argument guards

[Expressions](#expressions-1):
+ Query expressions, `sizeof` and other unlisted expressions
+ Assignments, increments and decrements used as values
+ `/` and `%` on signed integers
+ Bitwise operators on enums without `Flags`
+ Most casts
+ Interpolated strings with most hole types, alignments or formats
+ Most uses of `as`
+ `??=`
+ Some uses of `?.` and `?[]`
+ Unlisted operators and operand types
+ Comparisons with `null` of non-nullable values
+ `==` on most type parameters
+ Most element accesses
+ Most ranges and indices from the end, `System.Index` and `System.Range` values
+ Spread elements of unsupported sources
+ Nested and index initializers
+ Some calls in object initializers
+ Some collection expressions
+ Throw expressions in lambdas, unhoistable `switch` arms or contracts
+ Lambdas with state, outside closures and LINQ
+ Comparisons of function values
+ List patterns and unlisted patterns
+ `&` and `|` on `bool?`
+ `Deconstruct` calls
+ Calls of generated record members such as `ToString()`
+ Members of type parameter values through types that are not bounds
+ `??` on unsupported types
+ Unlisted LINQ methods and most unconsumed LINQ chains
+ Closures that can throw
+ Some captured variables

[Contracts and features left out](#contracts-and-features-left-out):
+ Invalid contract tags
+ Contract conditions with calls
+ Most asynchronous code beyond tasks and `await`, such as `async void` and `await foreach`
+ `volatile` fields and `Interlocked`
+ Preconditions using `this` on bypassed accessors
+ Invariants that read mutable state, classes with invariants as type parameter bounds
+ Unsupported `MemberNotNull` members
+ Some old values in constructor postconditions
+ Some `<unverified>` members
+ Misplaced loop invariants and `Position` reads, loop invariants that use variables declared in the loop

### Type Declarations and Identifiers

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 0 | `None` | No unsupported feature: the empty value of `Unsupported` | [Unsupported Class](#unsupported-class) |
| 1001 | `UnsupportedSymbolKind` | A listed symbol, or a dependency, that is not a class, a record, an interface, an enum, a readonly structure or a delegate type, such as a method, or a ref struct other than `ReadOnlySpan<T>` and `Span<T>` | [Translate](#translate-method) |
| 1002 | `SymbolWithoutSource` | A symbol with no source that is not in a compilation of the list, not declared in the CAWD framework, and not an external type or a declared member of one, such as a type of an assembly that the contract catalog doesn't know, or a .NET type that the framework doesn't declare, a generated member that is not declared, a field of a generated or unverified type, or a generated field, constructor, operator or event of a type written by hand | [Referenced Assemblies](#referenced-assemblies), [Translate](#translate-method), [Translation To Dafny](#translation-to-dafny), [Generated Code](#generated-code) |
| 1003 | `UnsupportedModifier` | A modifier that is not listed as supported or ignored | All sections with *modifiers* |
| 1004 | `UnsupportedAttribute` | An attribute that the Attributes section doesn't list as ignored | [Attributes](#attributes) |
| 1005 | `HashCollision` | Two different identifiers with the same hash | [Identifiers](#identifiers) |
| 1006 | `SeveralRootMethods` | A method that overrides or implements several root methods | [Identifiers](#identifiers) |
| 1007 | `GenericBaseTwice` | The same generic class or interface in the bases with different type arguments | [Class](#class), [Interface](#interface) |
| 1008 | `InheritedSignatureConflict` | Two different inherited methods with the same signature | [Class](#class), [Interface](#interface) |
| 1009 | `UnsupportedMemberKind` | A member of an interface that is not a method or a property, such as a nested type | [Interface](#interface) |
| 1010 | `PartialMethod` | A partial method | [Class](#class) |
| 1011 | `FrameworkBaseClass` | A base class declared in the framework that the framework manifest doesn't list as derivable, or an external type used as a base class, or a generated type used as the base class of a class of the compilation | [Class](#class), [Exception Classes](#exception-classes) |
| 1012 | `InterfaceStaticMember` | A static member in an interface | [Interface](#interface) |
| 1013 | `InterfaceMemberWithBody` | A default interface method or accessor, including a `virtual` member of an interface | [Interface](#interface), [Method](#method) |
| 1014 | `MutableStructure` | A structure or a record structure without `readonly`, or a value of a structure declared in the framework that is not readonly in .NET, or the use of an instance member of a structure of an external, generated or unverified type that is not readonly | [Readonly Structures](#readonly-structures), [External Types](#external-types), [Generated Code](#generated-code) |
| 1015 | `StructureWithBases` | A structure that implements an interface | [Readonly Structures](#readonly-structures) |
| 1016 | `RecordInheritance` | A record that derives from a record, or that is the base of a record | [Records](#records) |
| 1017 | `AbstractRecord` | An abstract record | [Records](#records) |
| 1018 | `RecordCustomEquality` | A record that declares its own copy constructor or equality operators, or an `Equals` method whose expression is not supported | [Records](#records), [Record Equality](#record-equality) |
| 1019 | `RecordFieldWithoutEquality` | A record with a field whose type has no supported `==` | [Record Equality](#record-equality) |
| 1020 | `TopLevelStatements` | Top-level statements, and the `Program` class that C# generates for them | [Class](#class) |
| 1021 | `UnionType` | A union type, declared with `union`, and a union conversion | [Readonly Structures](#readonly-structures) |

### Members

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 2001 | `ExplicitInterfaceImplementation` | An explicit implementation of an interface method or property | [Method](#method), [Properties](#properties) |
| 2002 | `MethodHiding` | A method with the signature of a base method that it doesn't override or implement | [Method](#method) |
| 2003 | `MethodWithoutBody` | A method without body that is not abstract, such as an `extern` method | [Class](#class) |
| 2004 | `ReadonlyFieldAssignment` | An assignment of a `readonly` field outside the first phase of a constructor, or of a `readonly` static field outside the static constructor | [Fields](#fields), [Phase One Assignments](#phase-one-assignments), [Static Field Access](#static-field-access) |
| 2005 | `FieldNotInitialized` | A field without default value that is not assigned in the first phase of a constructor | [Phase One Assignments](#phase-one-assignments) |
| 2006 | `ReadonlyFieldAssignedTwice` | A `readonly` field assigned more than once in the first phase | [Phase One Assignments](#phase-one-assignments) |
| 2007 | `StaticFieldWithoutInitializer` | A static field without default value and without initializer | [Static State](#static-state) |
| 2008 | `StaticFieldInGenericType` | A static field or static auto-property in a generic class | [Static State](#static-state) |
| 2009 | `IndexerDeclaration` | An indexer declared in a class of the compilation | [Properties](#properties) |
| 2010 | `PropertyWithMixedAccessors` | A property with accessors with and without body, such as with the `field` keyword in a `get` or `set` accessor | [Properties](#properties) |
| 2011 | `PropertyInitializer` | An initializer on a property that is not an auto-property | [Properties](#properties) |
| 2012 | `InitAccessorWithBody` | An `init` accessor with a body that is not a supported normalization, or a `required` property whose accessors have a body | [Properties](#properties), [Object and Collection Initializers](#object-and-collection-initializers) |
| 2013 | `PureGetterNotEligible` | A `get` accessor that must be a pure getter and is not pure-eligible | [Pure Getters](#pure-getters) |
| 2014 | `AssignedPrimaryConstructorParameter` | A primary constructor parameter that is assigned or passed as `ref` or `out` | [Primary Constructors](#primary-constructors) |
| 2015 | `UnsupportedParameterModifier` | A parameter modifier that is not supported, such as `scoped` on a parameter that is not a span, `params` on a type that is not an array or `ReadOnlySpan<T>`, an `out` or `ref` parameter of a constructor, or a modifier on a primary constructor or lambda parameter | [Parameters](#parameters), [Primary Constructors](#primary-constructors), [Lambda Expression](#lambda-expression) |
| 2016 | `ParameterAssignment` | An assignment of a parameter that is neither `ref` nor `out` | [Parameters](#parameters) |
| 2017 | `LocalFunctionCapture` | A local function that uses a variable it cannot capture, or assigns a captured variable | [Local Function Statement](#local-function-statement) |
| 2018 | `MethodGroupConversion` | A method group converted to a `Func` type, other than that of a framework function that reads no mutable state, or to a closure type when the method doesn't return the type that the delegate returns, has `out` or `ref` parameters, type parameters or a sequence parameter, or is a local function, an extension member or a method of a structure | [Local Function Statement](#local-function-statement), [Function Types](#function-types), [Method Groups](#method-groups) |
| 2019 | `UserDefinedOperator` | A user-defined operator or conversion, declared or used, other than an operator of a framework type that the framework declares as a framework function, or the equality of a generated or unverified record | [Generated Code](#generated-code), [Structure Equality](#structure-equality), [Class](#class), [Binary Operators](#binary-operators) |
| 2020 | `EventDeclaration` | An event, declared or used | [Function Types](#function-types) |
| 2021 | `Finalizer` | A finalizer | [Class](#class) |
| 2022 | `RefReturnOrLocal` | A `ref` return, a `ref` local, or a `ref` iteration variable | [Foreach Statement](#foreach-statement), [Local Variable Declaration](#local-variable-declaration) |
| 2023 | `UnsupportedExtensionMember` | An extension operator, an extension member that is `virtual`, `abstract` or `override`, or an extension block with a `ref`, `in`, `ref readonly` or `scoped` receiver | [Extension Blocks](#extension-blocks) |

### Types and Conversions

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 3001 | `UnsupportedType` | A type that is not listed, such as `object` or `dynamic` | [Types](#types) |
| 3002 | `FloatingPoint` | An operation on `float` or `double` that is not supported, such as `%`, or an operator on `float?` or `double?` | [Floating Point](#floating-point) |
| 3003 | `DecimalType` | The operator `%` on `decimal`, or a cast between `decimal` and `float`, `double` or an enum | [Decimal](#decimal) |
| 3004 | `PointerType` | A pointer or a function pointer | [Types](#types) |
| 3005 | `NullableTypeParameter` | A type parameter with the `?` annotation | [Types](#types), [Nullable Value Types](#nullable-value-types) |
| 3006 | `NullableAnnotationConversion` | A conversion between types that differ only in the nullable annotations of their type arguments or elements, or a method whose types differ from those of the method that it overrides or implements in these annotations, or at the top level for a method that is abstract, an `init` accessor, a virtual or overriding pure getter, or has `ref` or `out` parameters or contracts | [Types](#types), [Array Conversions](#array-conversions), [Methods With Different Nullable Annotations](#methods-with-different-nullable-annotations) |
| 3007 | `VarianceConversion` | A conversion that relies on variance, including array covariance | [Type Parameters](#type-parameters), [Array Conversions](#array-conversions), [Function Types](#function-types) |
| 3008 | `StringConversion` | A conversion of `string` to another type, or `string` as the type argument of a type parameter with the `class` constraint | [Strings](#strings) |
| 3009 | `ArrayConversion` | A conversion of an array to `System.Array`, `object` or an interface | [Array Conversions](#array-conversions) |
| 3010 | `StructureBoxing` | A conversion of a structure to `object` or to an interface, other than a supported conversion of `ImmutableArray<T>` | [Structure Equality](#structure-equality), [Collection Structure Conversions](#collection-structure-conversions) |
| 3011 | `MultidimensionalArray` | A multidimensional array | [Arrays](#arrays) |
| 3012 | `UnsupportedArrayMember` | A member of an array other than `Length`, such as `LongLength`, `Rank` or `Clone()` | [Array Length](#array-length) |
| 3013 | `TypeParameterArrayCreation` | `new T[n]` with a type parameter `T` | [Array Creation](#array-creation) |
| 3014 | `TupleArity` | A tuple with fewer than 2 or more than 7 elements | [Tuples](#tuples) |
| 3015 | `TupleElementAssignment` | An assignment of an element of a tuple | [Tuples](#tuples) |
| 3016 | `UnsupportedConstraint` | A constraint that is not supported, such as `struct`, `unmanaged`, `new()` or a type parameter, or a constraint on a structure | [Type Parameters](#type-parameters), [Readonly Structures](#readonly-structures) |
| 3017 | `ConstraintWithBases` | A class or interface constraint that has bases | [Type Parameters](#type-parameters) |
| 3018 | `NullableFunction` | A `Func` type that can be `null` | [Function Types](#function-types) |
| 3019 | `UnsupportedDelegateType` | A delegate type that is not a `Func` type and is not declared in the framework or in the compilation, a declared delegate type with a variant type parameter, a `ref`, `out` or `in` parameter, or a result returned by reference, and an expression tree | [Function Types](#function-types), [Delegate Types](#delegate-types), [Lambda Expression](#lambda-expression) |
| 3020 | `StructureWithoutDefault` | The default value of a structure that has a field without default value | [Structure Constructors](#structure-constructors) |
| 3021 | `RationalMember` | A member of `mpq_t` or `mpz_t` of MpfrDotNet that the framework doesn't declare, such as `/` and `%` on `mpz_t`, `ToString` or a member that modifies an instance, and a constructor from a string that is not a constant or whose text is not supported | [Exact Rationals](#exact-rationals) |
| 3022 | `ExternalAssemblyVersion` | A version of an external assembly, such as MpfrDotNet, that the framework manifest doesn't list for it | [Exact Rationals](#exact-rationals) |

### Statements

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 4001 | `UnsupportedStatement` | A statement that is not listed, such as `goto`, a labeled statement, a `checked` or `unchecked` block, `unsafe` or `fixed` | [Statements](#statements) |
| 4002 | `GotoCase` | `goto case` or `goto default` | [Switch Statement](#switch-statement) |
| 4003 | `ContinueInFor` | `continue` in a `for` loop | [For Statement](#for-statement) |
| 4004 | `ContinueWithHoistedCondition` | `continue` in a loop whose condition contains a hoisted call | [Loop Conditions](#loop-conditions) |
| 4005 | `JumpOutOfFinally` | A `break` or `continue` that leaves a `try` statement that has a `finally` block | [Break and Continue Statements](#break-and-continue-statements), [Switch Statement](#switch-statement) |
| 4006 | `ExceptionFilter` | An exception filter that calls a method that can throw, or that contains a throw expression | [Try Statement](#try-statement) |
| 4007 | `UnsupportedCollection` | A `foreach` over a collection that is not an array, a framework collection or a LINQ chain, such as `IEnumerable<T>` | [Foreach Statement](#foreach-statement) |
| 4008 | `ForeachExplicitConversion` | A `foreach` whose iteration variable needs an explicit conversion | [Foreach Statement](#foreach-statement) |
| 4009 | `LocalConstant` | *Obsolete since 1.0.* A local `const` declaration | [Local Variable Declaration](#local-variable-declaration) |
| 4010 | `SwitchSectionVariables` | A `switch` section with several labels that declares pattern variables | [Switch Statement](#switch-statement) |
| 4011 | `UnsupportedResource` | A `using` resource that is not a class or interface implementing `IDisposable`, or an `await using` resource that is not a class or interface implementing `IAsyncDisposable` | [Using Statement](#using-statement), [Await Using](#await-using) |
| 4012 | `UnsupportedLockType` | A `lock` on an expression that is not a class, an interface or `System.Threading.Lock` | [Lock Statement](#lock-statement) |
| 4013 | `UnsupportedAssignmentTarget` | An assignment target that is not supported, such as a field of a type parameter receiver | [Expression Statement](#expression-statement) |
| 4014 | `RefArgumentTarget` | A `ref` or `out` argument that is not a local variable, a `ref` or `out` parameter, a declaration or a discard | [Calls With Out and Ref Arguments](#calls-with-out-and-ref-arguments) |
| 4015 | `DuplicateRefArgument` | The same variable passed twice as `ref` or `out` in a call | [Calls With Out and Ref Arguments](#calls-with-out-and-ref-arguments) |
| 4016 | `RefArgumentInTry` | A `ref` or `out` argument of a method that can throw, in a `try` block, declared outside that block | [Calls With Out and Ref Arguments](#calls-with-out-and-ref-arguments) |
| 4017 | `InArgumentAliasing` | An `in` or `ref readonly` argument that is a field that is not `readonly`, or an array element | [In Parameters](#in-parameters) |
| 4018 | `Iterator` | A method that uses `yield` | [Statements](#statements) |
| 4019 | `AssertionNeedsHoisting` | The condition of a `Debug.Assert` call that contains a call, a creation, a pattern variable or a throw expression | [Assertions](#assertions) |
| 4020 | `UnsupportedArgumentGuard` | A throw helper of an argument exception that is not listed, used other than as an expression statement, or with arguments of a type that is not supported | [Argument Guards](#argument-guards) |

### Expressions

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 5001 | `UnsupportedExpression` | An expression that is not listed, such as a query expression or `sizeof`, or a `typeof` expression on a type with a type parameter that cannot use `TypeOf`, or a `with` expression on a value of a generated or unverified type | [Generated Code](#generated-code), [Expressions](#expressions), [Typeof Expression](#typeof-expression) |
| 5002 | `AssignmentAsValue` | An assignment, an increment or a decrement used as a value | [Expressions](#expressions) |
| 5003 | `SignedDivision` | `/` or `%` on a signed integer type | [Binary Operators](#binary-operators) |
| 5004 | `BitwiseOperator` | A bitwise operator on an enum without the `Flags` attribute | [Bitwise Operators on Enums](#bitwise-operators-on-enums), [Bitwise and Shift Operators](#bitwise-and-shift-operators) |
| 5005 | `UnsupportedCast` | A cast that is not between integer types, `char`, enums, or from a nullable value type | [Cast Expression](#cast-expression) |
| 5006 | `CheckedExpression` | *Obsolete since 1.0.* A `checked` or `unchecked` expression that is not constant | [Checked and Unchecked Expressions](#checked-and-unchecked-expressions) |
| 5007 | `InterpolatedString` | An interpolated string with a hole that is not a `string`, a `char` or an integer, with an alignment or a format, or converted to another type than `string` | [Interpolated Strings](#interpolated-strings) |
| 5008 | `AsOperator` | The `as` operator with a type that is not a class or an interface, or between types that are not related | [As Operator](#as-operator) |
| 5009 | `NullCoalescingAssignment` | The `??=` operator | [Expressions](#expressions) |
| 5010 | `NullConditional` | A `?.` or `?[]` operator used as the target of an assignment, or on a receiver whose type is not supported | [Null-Conditional Operators](#null-conditional-operators) |
| 5011 | `UnsupportedOperator` | An operator, or an operand type of an operator, that is not listed, such as `+` with a `string` and an `int` | [Binary Operators](#binary-operators), [Unary Operators](#unary-operators) |
| 5012 | `NullComparison` | A comparison with `null` of a value whose type cannot be `null`, outside of a contract condition and of a guard `if (x is null) throw ...;` | [Binary Operators](#binary-operators) |
| 5013 | `TypeParameterEquality` | `==` or `!=` on a type parameter without the `class` constraint, or with an operand of another type | [Binary Operators](#binary-operators) |
| 5014 | `UnsupportedElementAccess` | An element access other than on an array or through a framework function | [Element Access](#element-access) |
| 5015 | `RangeOrIndexFromEnd` | A range or an index from the end on a type other than an array, a `string` or a span, or a value of type `System.Index` or `System.Range` | [Ranges and Indices From the End](#ranges-and-indices-from-the-end) |
| 5016 | `SpreadElement` | A spread element `..` whose source is not an array, a framework collection or a LINQ chain | [Spread Elements](#spread-elements), [Object and Collection Initializers](#object-and-collection-initializers) |
| 5017 | `NestedInitializer` | A nested initializer or an index initializer, or an object initializer of a generated or unverified structure | [Object and Collection Initializers](#object-and-collection-initializers) |
| 5018 | `InitializerValueWithCall` | A call in the value of an `init` or `required` member in an object initializer, when the constructor can have an effect, or an argument of the creation contains a call | [Object and Collection Initializers](#object-and-collection-initializers) |
| 5019 | `UnsupportedCollectionExpression` | A collection expression whose type is not an array or a class with `Add`, or with a `with` element | [Object and Collection Initializers](#object-and-collection-initializers) |
| 5020 | `ThrowExpressionPosition` | A throw expression in a lambda, a `switch` expression arm that cannot be hoisted, or a contract | [Throw Expression](#throw-expression) |
| 5021 | `LambdaWithState` | A lambda that reads mutable state, calls a method, creates an object, assigns, or captures a variable that is assigned, other than a lambda converted to a closure type or given to a LINQ call | [Lambda Expression](#lambda-expression) |
| 5022 | `FunctionComparison` | A comparison of a `Func` value with `null` or with another `Func` value, of two values of a closure type, or of tuples or collections with elements of these types | [Function Types](#function-types), [Delegate Types](#delegate-types) |
| 5023 | `ListPattern` | A list pattern | [Patterns](#patterns) |
| 5024 | `UnsupportedPattern` | A pattern that is not listed, or a type pattern on a type that is not supported | [Patterns](#patterns) |
| 5025 | `LiftedBooleanLogic` | `&` or `\|` on `bool?` | [Nullable Value Types](#nullable-value-types) |
| 5026 | `UnsupportedDeconstruction` | A deconstruction that calls a `Deconstruct` method | [Deconstruction](#deconstruction) |
| 5027 | `RecordGeneratedMemberCall` | A call of a member generated for a record and not translated, such as `ToString()` | [Records](#records) |
| 5028 | `TypeParameterReceiver` | A member accessed on a type parameter value through a type that is not one of its bounds | [Call](#call), [Field Access](#field-access) |
| 5029 | `NullCoalescingOperand` | `??` with a left operand of a type that is not supported | [Null-Coalescing Operator](#null-coalescing-operator) |
| 5030 | `UnsupportedLinqCall` | A LINQ method or overload that is not listed, a chain that is not consumed in the expression where it is written, a source that is not an array, a framework collection, a chain or a sequence parameter, a stateful LINQ call that is not supported, a sequence parameter used other than as a source, the argument of a sequence parameter that reads mutable state, given to a method that is not read-only, or an argument of `List<T>.AddRange` that is not supported | [LINQ](#linq), [LINQ Calls With Effects](#linq-calls-with-effects), [Sequence Parameters](#sequence-parameters), [Read-Only Methods](#read-only-methods), [Copied Sequences](#copied-sequences) |
| 5031 | `ThrowingClosure` | A lambda converted to a closure type whose body can throw, or a method group converted to a closure type whose method can throw | [Closures](#closures) |
| 5032 | `UnsupportedCapture` | A local variable that must be boxed and has no initializer, is passed as an `out` or `ref` argument, or is a pattern, iteration, `catch` or `using` variable, or a lambda converted to a closure type that declares or calls a local function | [Lambdas](#lambdas) |

### Contracts and Features Left Out

| Value | Name | Feature | Section |
| ----- | ---- | ------- | ------- |
| 6001 | `InvalidContractTag` | A contract tag that is malformed, on a member that doesn't support it, with an `accessor` attribute that is not valid, or whose condition is not valid, or an `<invariant>` tag that the analyzer reports | [Contracts](#contracts), [Invariants](#invariants) |
| 6002 | `ConditionNeedsHoisting` | A condition of a contract or of a loop invariant, or a value of `Loop.Decreases`, that contains a call, a creation or a pattern variable | [Conditions](#conditions), [Conditions of Invariants](#conditions-of-invariants) |
| 6003 | `AsynchronousCode` | A task type in a position other than a return type or a task variable, an expression of a task type that is not a task expression, an `async` method or local function that returns `void`, an `async` lambda, `await foreach`, an asynchronous iterator, or an `await` whose operand is not supported | [Asynchronous Code](#asynchronous-code) |
| 6004 | `SharedState` | A `volatile` field or a method of `System.Threading.Interlocked` | [Shared State Between Threads](#shared-state-between-threads) |
| 6005 | `BypassedAccessorPreconditionWithThis` | A precondition that uses `this` on an `init` accessor, or on a `set` accessor bypassed by an assignment of the backing field | [Assignments That Bypass Accessors](#assignments-that-bypass-accessors) |
| 6006 | `InvariantReadsMutableState` | An invariant whose condition reads the mutable state of another value, such as the number of elements of a list | [Invariants](#invariants) |
| 6007 | `InvariantTypeAsBound` | A class with immutable invariants used as a bound of a type parameter | [Invariants](#invariants) |
| 6008 | `UnsupportedNotNullMember` | A member named by `MemberNotNull` or `MemberNotNullWhen` that is not a field or a property whose `get` accessor is a pure getter | [Nullable Analysis Attributes](#nullable-analysis-attributes) |
| 6009 | `OldValueInConstructor` | An old value in a postcondition of a constructor whose operand reads mutable state or uses `this` | [Contracts of Constructors](#contracts-of-constructors) |
| 6010 | `UnsupportedUnverifiedMember` | An `<unverified>` tag on a field, a constructor, an operator, a conversion or an event of a type that is not unverified, or on a member of a type that has invariants | [Unverified Code](#unverified-code) |
| 6011 | `MisplacedLoopInvariant` | A call of `Loop.Invariant` or `Loop.Decreases` that is not among the first statements of the body of a `while`, `for` or `foreach` statement or the last statements of the body of a `do` statement, or in a body that is not a block | [Placement of Invariants](#placement-of-invariants) |
| 6012 | `MisplacedLoopPosition` | A read of `Position` outside the condition of an invariant call of a loop | [Loop Position](#loop-position) |
| 6013 | `UnsupportedLoopPositionReceiver` | A read of `Position` on an expression that is not a name chain, or that matches the collection of no enclosing `foreach` statement | [Loop Position](#loop-position) |
| 6014 | `LoopInvariantOutOfScope` | A loop invariant, or a value of `Loop.Decreases`, that uses a local variable that is not in scope at the head of the loop, such as the iteration variable of the `foreach` statement | [Conditions of Invariants](#conditions-of-invariants) |
| 6015 | `UncheckedInvariantWrite` | An assignment, in code that is not translated, of the state read by an invariant over mutable state | [Invariants Over Mutable State](#invariants-over-mutable-state) |
| 6016 | `UnsupportedLoopTermination` | A second call of `Loop.Decreases` in the same loop, a call in a `foreach` statement, a call with an array as its second argument, or a value whose type is not an integer type | [Loop Termination](#loop-termination) |
| 6017 | `UnsupportedHelper` | A contract helper that is not translated, or that is used in a way that has no translation | [Contract Helpers](#contract-helpers) |
