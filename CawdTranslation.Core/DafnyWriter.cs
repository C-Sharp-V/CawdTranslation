namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Writes the content of a Dafny file, one token at a time, and records the counterpart of each token in the C# source.
/// </summary>
internal sealed class DafnyWriter
{
    private const string IndentText = "    ";
    private const char LineBreak = '\n';

    private static readonly Regex TokenPattern = new(@":=|==|->|\{:[a-z]+\}|[A-Za-z0-9_?]+| |\S", RegexOptions.CultureInvariant);

    private readonly StringBuilder Content = new();
    private readonly List<(TextSpan DafnySpan, Counterpart Counterpart)> TokenList = [];
    private int IndentLevel;
    private bool IsAtLineStart = true;

    /// <summary>
    /// Gets a value indicating whether nothing has been written.
    /// </summary>
    public bool IsEmpty => Content.Length == 0;

    /// <summary>
    /// Gets the text written so far.
    /// </summary>
    public string Text => Content.ToString();

    /// <summary>
    /// Gets or sets the action executed once, after the next line is written, or <see langword="null"/> if there is none.
    /// </summary>
    public Action? NextLineAction { get; set; }

    /// <summary>
    /// Writes a token, preceded by the indentation if it begins a line.
    /// </summary>
    /// <param name="token">The text of the token.</param>
    /// <param name="counterpart">The counterpart of the token in the C# source.</param>
    public void Write(string token, Counterpart counterpart)
    {
        if (IsAtLineStart)
        {
            for (int i = 0; i < IndentLevel; i++)
                _ = Content.Append(IndentText);

            IsAtLineStart = false;
        }

        TokenList.Add((new TextSpan(Content.Length, token.Length), counterpart));
        _ = Content.Append(token);
    }

    /// <summary>
    /// Writes a fixed text made of several tokens, which all have the same counterpart. The tokens are the identifiers and keywords, the operators <c>:=</c>, <c>==</c> and <c>-&gt;</c>, attributes such as <c>{:nowarn}</c>, and single punctuation characters. The spaces of the text are kept.
    /// </summary>
    /// <param name="text">The text, such as <c>modifies (iset o: object {:nowarn} | true)</c>.</param>
    /// <param name="counterpart">The counterpart of all the tokens.</param>
    public void WriteText(string text, Counterpart counterpart)
    {
        foreach (Match Token in TokenPattern.Matches(text))
        {
            if (Token.Value == " ")
                WriteSpace();
            else
                Write(Token.Value, counterpart);
        }
    }

    /// <summary>
    /// Writes the content of a fragment, such as a translated expression, with the counterparts of its tokens. The fragment is written on a single line, and is not changed.
    /// </summary>
    /// <param name="fragment">The fragment, which has no line break.</param>
    public void Append(DafnyWriter fragment)
    {
        if (fragment.Content.Length == 0)
            return;

        if (IsAtLineStart)
        {
            for (int i = 0; i < IndentLevel; i++)
                _ = Content.Append(IndentText);

            IsAtLineStart = false;
        }

        int Offset = Content.Length;

        foreach ((TextSpan DafnySpan, Counterpart Counterpart) in fragment.TokenList)
            TokenList.Add((new TextSpan(DafnySpan.Start + Offset, DafnySpan.Length), Counterpart));

        string Text = fragment.Content.ToString();
        _ = Content.Append(Text);
    }

    /// <summary>
    /// Writes a space between two tokens.
    /// </summary>
    public void WriteSpace()
        => Content.Append(' ');

    /// <summary>
    /// Ends the current line.
    /// </summary>
    public void WriteLine()
    {
        _ = Content.Append(LineBreak);
        IsAtLineStart = true;

        Action? Next = NextLineAction;

        NextLineAction = null;
        Next?.Invoke();
    }

    /// <summary>
    /// Increases the indentation of the lines that follow.
    /// </summary>
    public void Indent()
        => IndentLevel++;

    /// <summary>
    /// Decreases the indentation of the lines that follow.
    /// </summary>
    public void Unindent()
        => IndentLevel--;

    /// <summary>
    /// Creates the Dafny file, whose token map gives the counterpart of each token, with the approximate counterparts resolved from the neighboring tokens.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <returns>The file.</returns>
    public DafnyFile ToFile(string name)
        => new() { Name = name, Content = Content.ToString(), TokenMap = GetTokenMap() };

    // An approximate counterpart is an empty span at the start of the counterpart of the next token whose counterpart is not approximate,
    // or, if there is none, at the end of the counterpart of the previous one.
    private ImmutableArray<TokenMapping> GetTokenMap()
    {
        Counterpart?[] NextExactArray = new Counterpart?[TokenList.Count];
        Counterpart? NextExact = null;

        for (int i = TokenList.Count - 1; i >= 0; i--)
        {
            NextExactArray[i] = NextExact;

            if (!TokenList[i].Counterpart.IsApproximate)
                NextExact = TokenList[i].Counterpart;
        }

        ImmutableArray<TokenMapping>.Builder Builder = ImmutableArray.CreateBuilder<TokenMapping>(TokenList.Count);
        Counterpart? PreviousExact = null;

        for (int i = 0; i < TokenList.Count; i++)
        {
            (TextSpan DafnySpan, Counterpart Counterpart) = TokenList[i];

            if (!Counterpart.IsApproximate)
                PreviousExact = Counterpart;

            Counterpart Resolved = Resolve(Counterpart, NextExactArray[i], PreviousExact);
            Builder.Add(new TokenMapping { DafnySpan = DafnySpan, CSharpFilePath = Resolved.FilePath, CSharpSpan = Resolved.Span });
        }

        return Builder.MoveToImmutable();
    }

    private static Counterpart Resolve(Counterpart counterpart, Counterpart? nextExact, Counterpart? previousExact)
        => !counterpart.IsApproximate
            ? counterpart
            : nextExact is not null
                ? nextExact with { Span = new TextSpan(nextExact.Span.Start, 0), IsApproximate = true }
                : previousExact is not null
                    ? previousExact with { Span = new TextSpan(previousExact.Span.End, 0), IsApproximate = true }
                    : counterpart;
}
