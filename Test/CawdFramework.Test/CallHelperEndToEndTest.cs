namespace CSharpV.Cawd.Framework.Test;

using NUnit.Framework;

// These tests translate methods whose conditions use the helpers on calls, Succeeds and IsSafeCall, and verify them with Dafny.
[TestFixture]
internal class CallHelperEndToEndTest
{
    private const string Types = """
        public static class Reader
        {
            private static readonly int Limit = 3;

            // Only the tests of this program would set it.
            public static int MaxDepth { get; internal set; } = 64;

            /// <nothrow/>
            public static bool TryRead(string text, int start, out int value)
            {
                ArgumentNullException.ThrowIfNull(text);

                List<int> PositionList = new();

                value = 0;

                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == ',')
                        PositionList.Add(i);

                    value = PositionList.Count;
                }

                return value > start && value < MaxDepth;
            }

            /// <nothrow/>
            public static bool IsLong(string text)
            {
                int Length = text.Length;

                return Length > Limit;
            }
        }
        """;

    private const string ProvedCases = """
        public static class ChecksBeforeCall
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text)
            {
                if (Reader.TryRead(text, 1, out _))
                    return Use(text);

                return 0;
            }
        }

        public static class HasSamePrecondition
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Call(string text)
                => Use(text);
        }

        public static class ReturnsNamedResult
        {
            /// <nothrow/>
            /// <postcondition condition="result == Proof.Succeeds(Reader.TryRead(text, 1, out _))"/>
            public static bool Read(string text)
            {
                return Reader.TryRead(text, 1, out _);
            }
        }

        public static class StoresNamedResult
        {
            /// <nothrow/>
            /// <postcondition condition="result == Proof.Succeeds(Reader.TryRead(text, 1, out _))"/>
            public static bool Read(string text)
            {
                bool IsRead = Reader.TryRead(text, 1, out int Value);

                return IsRead;
            }
        }

        public static class ReadsConstant
        {
            /// <nothrow/>
            /// <postcondition condition="result == Proof.Succeeds(Reader.IsLong(text))"/>
            public static bool Read(string text)
            {
                return Reader.IsLong(text);
            }
        }

        public static class CallsNet
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text)
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int Value))
                    return Use(text);

                return 0;
            }
        }

        public static class NamesExpression
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(text.Length &gt; 3)" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text)
            {
                if (text.Length > 3)
                    return Use(text);

                return 0;
            }
        }

        public static class NamesElements
        {
            /// <nothrow/>
            /// <precondition condition="texts.Content.All(x =&gt; Proof.Succeeds(Reader.TryRead(x, 1, out _)))" cref="System.ArgumentException"/>
            public static int Use(string[] texts)
                => texts.Length;

            /// <nothrow/>
            /// <precondition condition="texts.Content.All(x =&gt; Proof.Succeeds(Reader.TryRead(x, 1, out _)))" cref="System.ArgumentException"/>
            public static int Call(string[] texts)
                => Use(texts);
        }

        public static class ReadsSpecialCharacters
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, start, out _))" cref="System.ArgumentException"/>
            public static int Use(string text, int start)
                => start;

            /// <nothrow/>
            public static int Call(string text)
            {
                if (Reader.TryRead("a),(b\"", text.Length, out int Value))
                    return Use("a),(b\"", text.Length);

                return 0;
            }
        }

        public static class HasValidPattern
        {
            /// <nothrow/>
            /// <precondition condition="Proof.IsSafeCall(new Regex(pattern))" cref="System.ArgumentException"/>
            public static int Use(string pattern)
                => pattern.Length;

            /// <nothrow/>
            public static int Call()
                => Use("[a-z]+(b)");

            /// <nothrow/>
            public static int CallInBody()
            {
                int Length = Use("[0-9]");

                return Length;
            }

            /// <nothrow/>
            /// <precondition condition="Proof.IsSafeCall(new Regex(pattern))" cref="System.ArgumentException"/>
            public static int CallWithSameParameter(string other, string pattern)
                => Use(pattern);
        }
        """;

    // The last method of each class doesn't meet the precondition of the first one.
    private const string RefusedCases = """
        public static class DoesNotCheck
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text)
                => Use(text);
        }

        public static class ChecksOtherArgument
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text)
            {
                if (Reader.TryRead(text, 2, out _))
                    return Use(text);

                return 0;
            }
        }

        public static class ChecksOtherText
        {
            /// <nothrow/>
            /// <precondition condition="Proof.Succeeds(Reader.TryRead(text, 1, out _))" cref="System.ArgumentException"/>
            public static int Use(string text)
                => text.Length;

            /// <nothrow/>
            public static int Call(string text, string other)
            {
                if (Reader.TryRead(other, 1, out _))
                    return Use(text);

                return 0;
            }
        }

        public static class HasInvalidPattern
        {
            /// <nothrow/>
            /// <precondition condition="Proof.IsSafeCall(new Regex(pattern))" cref="System.ArgumentException"/>
            public static int Use(string pattern)
                => pattern.Length;

            /// <nothrow/>
            public static int Call()
                => Use("[a-z");
        }

        public static class HasUnknownPattern
        {
            /// <nothrow/>
            /// <precondition condition="Proof.IsSafeCall(new Regex(pattern))" cref="System.ArgumentException"/>
            public static int Use(string pattern)
                => pattern.Length;

            /// <nothrow/>
            public static int Call(string pattern)
                => Use(pattern);
        }

        public static class NamesInvalidConstant
        {
            /// <nothrow/>
            /// <precondition condition="Proof.IsSafeCall(Guid.Parse(&quot;x&quot;))" cref="System.ArgumentException"/>
            public static int Use(int value)
                => value;

            /// <nothrow/>
            public static int Call()
                => Use(1);
        }
        """;

    [Test]
    [Category("Collections")]
    public void TestProved()
        => HelperCases.CheckProved(Types, ProvedCases);

    [Test]
    [Category("Collections")]
    public void TestRefused()
        => HelperCases.CheckRefused(Types, RefusedCases, count: 6);

    [Test]
    public void TestTranslation()
        => HelperCases.CheckTranslated(Types, ProvedCases, ["assume {:axiom} h_1 == CallResult<(", "requires IsSafeCall<(", "assume {:axiom} IsSafeCall<("]);
}
