namespace CSharpV.Cawd.Translation;

using System;
using System.IO;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Translates C# code to Dafny.
/// </summary>
#pragma warning disable CSL1004 // Consider using a record: the constructor must be internal, so that only the factory creates instances, and a primary constructor can't be.
public class Translator
#pragma warning restore CSL1004
{
    #region Init
    /// <summary>
    /// Initializes a new instance of the <see cref="Translator"/> class.
    /// </summary>
    /// <param name="options">The options of the translation.</param>
    /// <param name="framework">The description of what the CAWD framework declares.</param>
    internal Translator(TranslatorOptions options, FrameworkDescription framework)
    {
        Options = options;
        Framework = framework;
    }
    #endregion

    #region Properties
    /// <summary>
    /// Gets the options of the translation.
    /// </summary>
    internal TranslatorOptions Options { get; }

    /// <summary>
    /// Gets the description of what the CAWD framework declares.
    /// </summary>
    internal FrameworkDescription Framework { get; }
    #endregion

    /// <summary>
    /// Opens a new read-only stream on the Dafny library of the CAWD framework, <c>CawdFramework.doo</c>, positioned at the beginning.
    /// </summary>
    /// <returns>The stream, which the caller disposes of.</returns>
    /// <exception cref="InvalidOperationException">The framework is missing from the translation library.</exception>
    public static Stream OpenFrameworkLibrary()
        => FrameworkResources.Open(FrameworkResources.LibraryName);

    /// <summary>
    /// Translates symbols of a compilation.
    /// </summary>
    /// <param name="compilation">The compilation whose code can be translated.</param>
    /// <param name="symbols">The symbols to translate.</param>
    /// <returns>The result of the translation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An element of <paramref name="symbols"/> is <see langword="null"/>.</exception>
    public TranslationResult Translate(Compilation compilation, ReadOnlySpan<ISymbol> symbols)
    {
        ArgumentNullException.ThrowIfNull(compilation);

        return Translate([compilation], symbols);
    }

    /// <summary>
    /// Translates symbols of a list of compilations, such as the compilations of the projects of a solution.
    /// </summary>
    /// <param name="compilations">The compilations whose code can be translated.</param>
    /// <param name="symbols">The symbols to translate.</param>
    /// <returns>The result of the translation.</returns>
    /// <exception cref="ArgumentException"><paramref name="compilations"/> is empty, or contains <see langword="null"/>, or contains two compilations whose assemblies have the same name and version; or an element of <paramref name="symbols"/> is <see langword="null"/>.</exception>
    public TranslationResult Translate(ReadOnlySpan<Compilation> compilations, ReadOnlySpan<ISymbol> symbols)
    {
        ValidateCompilations(compilations);
        ValidateSymbols(symbols);

        using TranslationSession Session = new(Options, Framework, [.. compilations]);

        return Session.Run(symbols);
    }

    private static void ValidateCompilations(ReadOnlySpan<Compilation> compilations)
    {
        if (compilations.IsEmpty)
            throw new ArgumentException("The list of compilations is empty.", nameof(compilations));

        for (int i = 0; i < compilations.Length; i++)
        {
            Compilation Item = compilations[i] ?? throw new ArgumentException("The list of compilations contains a null element.", nameof(compilations));
            AssemblyIdentity Identity = Item.Assembly.Identity;

            for (int j = 0; j < i; j++)
                if (IsSameAssembly(compilations[j].Assembly.Identity, Identity))
                    throw new ArgumentException($"The list of compilations contains two compilations of the assembly {Identity.Name} {Identity.Version}.", nameof(compilations));
        }
    }

    private static bool IsSameAssembly(AssemblyIdentity first, AssemblyIdentity second)
        => string.Equals(first.Name, second.Name, StringComparison.OrdinalIgnoreCase) && first.Version == second.Version;

    private static void ValidateSymbols(ReadOnlySpan<ISymbol> symbols)
    {
        foreach (ISymbol Item in symbols)
            if (Item is null)
                throw new ArgumentException("The list of symbols contains a null element.", nameof(symbols));
    }
}
