# CAWD Translation

The translation library of the Contract Analysis With Dafny (CAWD) toolchain of C#V. It translates C# code, given as Roslyn compilations, to Dafny, so that Dafny can verify it: the contracts written in documentation tags (`<precondition>`, `<postcondition>`, `<invariant>`, `<nothrow>`), and the absence of runtime errors such as overflows, `null` dereferences and indices out of range. Dafny errors can be mapped back to the C# source.

The package embeds the CAWD framework, a Dafny library that declares the .NET types that the translated code uses, such as `string`, `List<T>` and `ImmutableArray<T>`.

## Usage

```cs
using CSharpV.Cawd.Translation;

Translator Translator = TranslatorFactory.Create(new TranslatorOptions());
TranslationResult Result = Translator.Translate(compilations, symbols);

if (Result.Status == TranslationStatus.Unsupported)
{
    foreach (Unsupported Feature in Result.UnsupportedFeatures)
        Console.WriteLine(Feature.Message); // For example: CAWD4002: The statement goto case 1; is not supported.

    return;
}

foreach (DafnyFile File in Result.DafnyFiles)
    System.IO.File.WriteAllText(Path.Combine(directory, File.Name), File.Content);

using Stream Library = Translator.OpenFrameworkLibrary();
using FileStream Output = System.IO.File.Create(Path.Combine(directory, "CawdFramework.doo"));
Library.CopyTo(Output);
```

Then verify the files with Dafny 4.11:

```text
dafny verify --type-system-refresh --library CawdFramework.doo <the .dfy files>
```

The `TokenMap` of each `DafnyFile` gives the C# span of each Dafny token, and `IdentifiersHashTable` the C# name of each hashed Dafny identifier, so that the errors of Dafny can be reported on the C# code.

Each unsupported feature has a stable code, `CAWDnnnn`, whose help page describes the feature and suggests workarounds. See the [repository](https://github.com/C-Sharp-V/CawdTranslation) for the help pages and the specifications.
