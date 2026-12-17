# CAWD Translation

[![Build status](https://ci.appveyor.com/api/projects/status/vrpxatyc29a46j6t?svg=true)](https://ci.appveyor.com/project/dlebansais/cawdtranslation)
[![codecov](https://codecov.io/gh/C-Sharp-V/CawdTranslation/graph/badge.svg?token=6RO3TYXRLA)](https://codecov.io/gh/C-Sharp-V/CawdTranslation)
[![CodeFactor](https://www.codefactor.io/repository/github/c-sharp-v/cawdtranslation/badge)](https://www.codefactor.io/repository/github/c-sharp-v/cawdtranslation)
[![NuGet](https://img.shields.io/nuget/v/C-Sharp-V.CawdTranslation.svg)](https://www.nuget.org/packages/C-Sharp-V.CawdTranslation)

The translation library and the framework of the Contract Analysis With Dafny (CAWD) toolchain of C#V.

Dafny verifies what C# cannot: preconditions and postconditions, invariants, and the absence of runtime errors such as overflows, `null` dereferences and indices out of range. Rather than adding these checks to C#, the CAWD toolchain translates C# code to Dafny, lets Dafny verify it, and maps the errors of Dafny back to the C# source. Contracts are written in documentation tags, such as `<precondition>`, `<postcondition>`, `<invariant>` and `<nothrow>`, as specified by the C#V Analyzer.

## Projects

| Project | Content |
| ------- | ------- |
| `CawdTranslation` | The translation library, `CSharpV.Cawd.Translation`, packaged as `C-Sharp-V.CawdTranslation`. It translates Roslyn compilations to Dafny files, and embeds the CAWD framework. |
| `CawdTranslation.Core`, `CawdTranslation.Analysis`, `CawdTranslation.Expressions`, `CawdTranslation.Statements` | The internal assemblies of the translation library, in the same package. |
| `CawdFramework` | The framework builder, `CSharpV.Cawd.Framework`, a .NET 10 tool that builds the CAWD framework. It is not packaged. |
| `Test/CawdTranslation.Core.Test` | The tests of the `Core` assembly of the translation library. |
| `Test/CawdTranslation.Analysis.Test` | The tests of the `Analysis` assembly of the translation library. |
| `Test/CawdTranslation.Expressions.Test` | The tests of the `Expressions` assembly of the translation library. |
| `Test/CawdTranslation.Statements.Test` | The tests of the `Statements` assembly of the translation library. |
| `Test/CawdTranslation.Test` | The tests of the translation library that translate whole programs, and don't run Dafny. |
| `Test/CawdTranslation.Dafny.Test` | The tests that verify the translated code with Dafny, without the framework. |
| `Test/CawdFramework.Test` | The tests of the framework builder, and the end-to-end tests. |
| `Test/CawdTranslation.CSharpV.Test` | The tests of the C#V extensions, such as the `implies` operator, with the Roslyn assemblies of the C#V compiler in place of the stock ones. |
| `Tools/PublicDocumentation.cs` | A file-based program, run after each build of the translation library, that removes the internal members from the documentation files copied to `nuget` and `nuget-debug`. |

## Documentation

+ [Translation library specification](Doc/CAWD-TranslationLibrary-Specifications.md): the public API, and the translation of each C# construct to Dafny.
+ [Framework specification](Doc/CAWD-Framework-Specifications.md): the content of the framework, and how the builder produces it.
+ Help pages of the unsupported features, one for each code, from [CAWD1001](Doc/CAWD1001.md) to [CAWD6009](Doc/CAWD6009.md). The codes are listed in the Unsupported Feature Codes section of the translation library specification.

## Using the translation library

```cs
using CSharpV.Cawd.Translation;

Translator Translator = TranslatorFactory.Create(new TranslatorOptions());
TranslationResult Result = Translator.Translate(compilations, symbols);
```

`compilations` are the compilations whose code can be translated, such as those of the projects of a solution, and `symbols` the types or members to translate: the types they depend on are translated with them. If `Result.Status` is `TranslationStatus.Unsupported`, `Result.UnsupportedFeatures` lists the unsupported features found: the translation resumes after each of them, so that one run reports as many as it can. The `Message` of each begins with the code of the feature, such as `CAWD4002`, and its `Location` gives its location. `Result.UnsupportedFeature` is the first of them.

Otherwise, write the files of `Result.DafnyFiles`, and the framework library given by `Translator.OpenFrameworkLibrary()` to a file with the `.doo` extension, then run Dafny 4.11:

```text
dafny verify --type-system-refresh --library CawdFramework.doo <the .dfy files>
```

The `TokenMap` of each file and `Result.IdentifiersHashTable` map the tokens and the hashed identifiers of the Dafny code back to the C# source.

## The CAWD framework

The translated code uses .NET types, such as `string`, `List<T>` or `Exception`, whose code is not translated. The CAWD framework declares them for Dafny: it is a Dafny library, `CawdFramework.doo`, with its manifest, `CawdFramework.json`, which lists the declared types and members. Both are generated files, committed in `CawdTranslation/Resources` and embedded in the translation library.

The builder generates most declarations from the .NET reference assemblies and the contract catalog (`CSharpV.Contracts.Catalog`), and adds the hand-written Dafny models of `CawdFramework/Models`. The declared types are listed in `CawdFramework/Resources/ManifestSource.json`. After a change to the translation library, the contract catalog package, the reference pack, the manifest source or the models, run the builder, then build the translation library again:

```text
dotnet run --project CawdFramework -- <solution directory>
```

The output of the builder is deterministic, so the committed files can be compared with a new build.

## Building and testing

The solution requires the .NET 10 SDK. The tests and the framework builder also require Dafny 4.11, installed as a global .NET tool:

```text
dotnet tool install --global Dafny --version 4.11.0
```

The .NET tool does not include the Z3 solver that Dafny uses: install [Z3 4.12.1](https://github.com/Z3Prover/z3/releases/tag/z3-4.12.1) and add its `bin` folder to the `PATH`. Alternatively, the Windows release of Dafny, [dafny-4.11.0-x64-windows-2022.zip](https://github.com/dafny-lang/dafny/releases/tag/v4.11.0), includes Z3: extract it and add its `dafny` folder to the `PATH`. The CI build does the latter.

Run the tests with `dotnet test`. The end-to-end tests translate a reference program and the source of DataModel.Models, for net10.0 and netstandard2.0, and verify them with the embedded framework.

## License

MIT, see [LICENSE.txt](LICENSE.txt).
