namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;

/// <summary>
/// Reads the text of a translated call, <c>&lt;&lt;receiver&gt;&gt;.&lt;&lt;#name&gt;&gt;&lt;&lt;typeArguments&gt;&gt;(&lt;&lt;arguments&gt;&gt;)</c>.
/// </summary>
internal static class CallText
{
    /// <summary>
    /// Gets the receiver of a call.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <returns>The receiver, which is <c>this</c> if it is implicit.</returns>
    public static string GetReceiver(string call)
    {
        Scan(call, out int ArgumentStart);
        Scan(call[..ArgumentStart], '.', out int NameStart);

        return NameStart > 0 ? call[..NameStart] : "this";
    }

    /// <summary>
    /// Gets the arguments of a call.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <returns>The arguments, such as <c>x</c> and <c>y</c> for <c>m(x, y)</c>.</returns>
    public static List<string> GetArguments(string call)
    {
        Scan(call, out int ArgumentStart);

        List<string> ArgumentList = [];
        string Remaining = call[(ArgumentStart + 1)..^1];

        for (Scan(Remaining, ',', out int Separator); Separator > 0; Scan(Remaining, ',', out Separator))
        {
            ArgumentList.Insert(0, Remaining[(Separator + 1)..].Trim());
            Remaining = Remaining[..Separator];
        }

        if (Remaining.Length > 0)
            ArgumentList.Insert(0, Remaining);

        return ArgumentList;
    }

    private static void Scan(string text, out int position)
        => Scan(text, '(', out position);

    // Finds the last character of a text that is equal to a mark, and that is not in parentheses, brackets or a literal.
    private static void Scan(string text, char mark, out int position)
    {
        int Depth = 0;
        char Quote = '\0';

        position = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char Current = text[i];

            if (Quote != '\0')
            {
                if (Current == '\\')
                    i++;
                else if (Current == Quote)
                    Quote = '\0';

                continue;
            }

            if (Depth == 0 && Current == mark)
                position = i;

            if (Current is '"' or '\'')
                Quote = Current;
            else if (Current is '(' or '[')
                Depth++;
            else if (Current is ')' or ']')
                Depth--;
        }
    }
}
