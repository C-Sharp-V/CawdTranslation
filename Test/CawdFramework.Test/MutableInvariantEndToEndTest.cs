namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate classes with invariants over mutable state, and verify them with Dafny: the programs that keep their invariants are verified, and those
// that break them are not.
[TestFixture]
internal class MutableInvariantEndToEndTest
{
    private const string AssertionError = "assertion might not hold";

    private const string Account = """
        #nullable enable
        namespace Sample;

        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Linq;
        using System.Threading.Tasks;

        /// <invariant condition="Balance &gt;= 0">The balance is never negative.</invariant>
        public class Account
        {
            /// <nothrow/>
            public Account()
            {
            }

            /// <nothrow/>
            public int Balance { get; private set; }

            /// <precondition cref="ArgumentOutOfRangeException" condition="amount &gt; 0 &amp;&amp; amount &lt;= int.MaxValue - Balance">The new balance can be represented.</precondition>
            /// <nothrow/>
            /// <postcondition condition="Balance &gt;= amount">The balance is increased.</postcondition>
            public void Deposit(int amount)
            {
                Balance = Balance + amount;
            }

            /// <precondition cref="ArgumentOutOfRangeException" condition="amount &gt; 0 &amp;&amp; amount &lt;= Balance">The balance is sufficient.</precondition>
            /// <nothrow/>
            public void Withdraw(int amount)
            {
                Balance -= amount;
            }

            /// <nothrow/>
            public void Log()
            {
            }

        """;

    private const string Range = """
        #nullable enable
        namespace Sample;

        using System;
        using System.Collections.Generic;
        using System.Diagnostics;

        /// <invariant condition="Low &lt;= High">The bounds are ordered.</invariant>
        /// <invariant condition="Low &gt;= 0">The bounds are not negative.</invariant>
        public class Range
        {
            /// <precondition cref="ArgumentOutOfRangeException" condition="low &gt;= 0 &amp;&amp; high &gt;= low">The bounds are ordered.</precondition>
            /// <nothrow/>
            public Range(int low, int high)
            {
                Low = low;
                High = high;
            }

            /// <nothrow/>
            public int Low { get; private set; }

            /// <nothrow/>
            public int High { get; private set; }

            /// <nothrow/>
            public int Length => High - Low;

            /// <nothrow/>
            public void Log()
            {
            }

        """;

    [TestCase(Account, "", TestName = "TestAccount")]
    [TestCase(Account, """
            /// <nothrow/>
            public static void Transfer(Account from, Account to, int amount)
            {
                if (amount > 0 && amount <= from.Balance && amount <= int.MaxValue - to.Balance)
                {
                    from.Balance -= amount;
                    to.Balance += amount;
                    from.Log();
                    Debug.Assert(to.Balance >= 0);
                }
            }
        """, TestName = "TestTwoAccounts")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Decrease(int count)
            {
                for (int i = 0; i < count && Balance > 0; i++)
                {
                    Balance--;
                    Log();
                }

                Debug.Assert(Balance >= 0);
            }

            /// <nothrow/>
            public void EmptyAll(List<Account> accounts)
            {
                foreach (Account Item in accounts)
                {
                    if (Item.Balance == 0)
                        continue;

                    Item.Balance = 0;
                }

                Debug.Assert(Balance >= 0);
            }
        """, TestName = "TestLoops")]
    [TestCase(Account, """
            /// <nothrow/>
            public async Task WithdrawLaterAsync(int amount)
            {
                await Task.Yield();

                if (amount > 0 && amount <= Balance)
                    Balance -= amount;
            }
        """, TestName = "TestAsynchronous")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Run(Action action)
            {
                action();
                Debug.Assert(Balance >= 0);
            }

            /// <nothrow/>
            public Action CreateReset() => () => Balance = 0;

            /// <nothrow/>
            public void Reset()
            {
                ResetCore();
                Debug.Assert(Balance >= 0);

                void ResetCore()
                {
                    Balance = 5;
                }
            }
        """, TestName = "TestClosureAndLocalFunction")]
    [TestCase(Account, """
            /// <nothrow/>
            public static Account Open() => new Account() { Balance = 10 };

            /// <nothrow/>
            public static int Use()
            {
                Account Opened = Open();
                Opened.Log();

                return int.MaxValue - Opened.Balance;
            }
        """, TestName = "TestCreation")]
    [TestCase(Account, """
            /// <exception cref="InvalidOperationException">The balance is not sufficient.</exception>
            public void Pay(int amount)
            {
                if (amount <= 0 || amount > Balance)
                    throw new InvalidOperationException();

                Balance -= amount;
            }
        """, TestName = "TestThrowing")]
    [TestCase(Account, """
            private readonly int[] History = [1, 2];

            private Account? Next;

            /// <nothrow/>
            public int Count => History.Length;

            /// <nothrow/>
            public void Link(Account other, int[] amounts)
            {
                Next = other;
                Next.Balance = Balance;

                do
                {
                    Balance = 3;
                }
                while (Balance < 0);

                foreach (int Amount in amounts)
                {
                    if (Amount < 0)
                        break;

                    Balance = Amount;
                }

                Debug.Assert(Balance >= 0);
            }
        """, TestName = "TestOtherMembers")]
    [TestCase(Account, """
            /// <nothrow/>
            public bool TryTake(int amount)
            {
                try
                {
                    if (amount < 0 || amount > Balance)
                        throw new InvalidOperationException();

                    Balance -= amount;
                    return true;
                }
                catch (InvalidOperationException)
                {
                    Balance = 0;
                    return false;
                }
                finally
                {
                    Log();
                }
            }
        """, TestName = "TestTryStatement")]
    [TestCase(Range, "", TestName = "TestTwoConditions")]
    [TestCase(Range, """
            /// <nothrow/>
            public void Shift(int offset)
            {
                if (offset > 0 && offset <= int.MaxValue - High)
                {
                    Low += offset;
                    High += offset;
                    Log();
                    Debug.Assert(Low <= High);
                }
            }

            /// <nothrow/>
            public static int GetLength(Range other)
            {
                other.Log();

                return other.High - other.Low;
            }

            /// <nothrow/>
            public int GetTwice(Range other)
            {
                other.Log();

                return Length - other.Length;
            }
        """, TestName = "TestTwoAssignments")]
    [Category("Contracts")]
    public void TestVerifies(string start, string members)
        => AssertVerifies($"{start}{members}\n}}\n");

    [TestCase(Account, """
            /// <nothrow/>
            public void Take(int amount)
            {
                Balance = amount;
            }
        """, TestName = "TestBrokenAtExit")]
    [TestCase(Account, """
            /// <nothrow/>
            public static void Take(Account other)
            {
                other.Balance = -1;
            }
        """, TestName = "TestBrokenOther")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Take()
            {
                Balance = -1;
                Log();
                Balance = 0;
            }
        """, TestName = "TestBrokenDuringCall")]
    [TestCase(Account, """
            /// <nothrow/>
            public async Task TakeAsync(int amount)
            {
                if (amount > 0 && amount <= Balance)
                {
                    await Task.Yield();
                    Balance = Balance - amount;
                }
            }
        """, TestName = "TestStaleCheck")]
    [TestCase(Account, """
            /// <exception cref="InvalidOperationException">Always.</exception>
            public void Take()
            {
                Balance = -1;

                throw new InvalidOperationException();
            }
        """, TestName = "TestBrokenAtExceptionalExit")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Take(int count)
            {
                for (int i = 0; i < count; i++)
                    Balance = -1;

                Balance = 0;
            }
        """, TestName = "TestBrokenInLoop")]
    [TestCase(Account, """
            /// <nothrow/>
            public static Account Open() => new Account() { Balance = -10 };
        """, TestName = "TestBrokenInitializer")]
    [TestCase(Account, """
            /// <nothrow/>
            public Action CreateTake() => () => Balance = -1;
        """, TestName = "TestBrokenInClosure")]
    [TestCase(Account, """
            /// <nothrow/>
            public bool TryTake(int amount)
            {
                try
                {
                    if (amount < 0)
                        throw new InvalidOperationException();

                    return true;
                }
                catch (InvalidOperationException)
                {
                    Balance = amount;
                    return false;
                }
            }
        """, TestName = "TestBrokenInCatch")]
    [TestCase(Account, """
            /// <nothrow/>
            public int Take()
            {
                try
                {
                    return 1;
                }
                finally
                {
                    Balance = -1;
                }
            }
        """, TestName = "TestBrokenInFinally")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Take(int[] amounts)
            {
                foreach (int Amount in amounts)
                {
                    if (Amount < 0)
                    {
                        Balance = Amount;
                        break;
                    }
                }
            }
        """, TestName = "TestBrokenBeforeBreak")]
    [TestCase(Account, """
            /// <nothrow/>
            public void Reset()
            {
                Balance = -5;
                ResetCore();

                void ResetCore()
                {
                    Balance = 5;
                }
            }
        """, TestName = "TestBrokenBeforeLocalFunction")]
    [TestCase(Range, """
            /// <nothrow/>
            public Range(int low)
            {
                Low = low;
            }
        """, TestName = "TestBrokenByConstructor")]
    [TestCase(Range, """
            /// <nothrow/>
            public void Shift(int offset)
            {
                if (offset > 0 && offset <= int.MaxValue - High)
                {
                    Low = High + offset;
                    Log();
                    High = int.MaxValue;
                }
            }
        """, TestName = "TestBrokenBetweenAssignments")]
    [Category("Contracts")]
    public void TestDoesNotVerify(string start, string members)
        => AssertDoesNotVerify($"{start}{members}\n}}\n");

    // The invariant of an object that is created is checked, and is known afterwards.
    [TestCase(Account, """
            /// <nothrow/>
            public static Account Open() => new Account() { Balance = 10 };
        """, new[] { "(h_1, q_" }, TestName = "The creation of an object with an invariant.")]
    [TestCase(Range, """
            /// <nothrow/>
            public Range(int low)
            {
                Low = low;
                High = low;
            }
        """, new[] { "    requires this.f_" }, TestName = "A constructor that assigns the properties of an invariant.")]
    public void TestCreation(string start, string members, string[] fragments)
    {
        string Text = GetText(Translate($"{start}{members}\n}}\n"));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (string Fragment in fragments)
            Assert.That(Text, Does.Contain(Fragment));
    }

    [Test]
    public void TestCopyOfRecord()
        => Assert.That(GetText(Translate(GetRecordSource("Value + 1"))), Does.Contain("assert (h_2."));

    // The balance is assigned before a call of each kind, which must be preceded by a check.
    [TestCase("this.Log();")]
    [TestCase("int Read = Compute(1);")]
    [TestCase("int Read = Compute(Compute(1));")]
    [TestCase("Pay();")]
    [TestCase("int Read = PayAll();")]
    [TestCase("Give(out int Read);")]
    [TestCase("bool Read = TryGive(out int Given);")]
    [TestCase("Limit = 3;")]
    [TestCase("Limit += 3;")]
    [TestCase("int Read = Slow;")]
    [TestCase("Slow++;")]
    [TestCase("Account Read = new Account();")]
    [TestCase("Node Read = new Node() { Value = 2 };")]
    [TestCase("Box Read = new Box(1);")]
    [TestCase("Node Read = node with { Value = 2 };")]
    [TestCase("action();")]
    [TestCase("Local(); void Local() { Pay(); }")]
    [TestCase("List<int> Read = new List<int>();")]
    [TestCase("List<int> Read = new List<int> { 1 };")]
    [TestCase("List<int> Read = [1, 2];")]
    [TestCase("list.Add(1);")]
    [TestCase("list[0] = 1;")]
    [TestCase("foreach (int Item in list) { }")]
    [TestCase("for (int i = 0; i < 2; i++) { }")]
    [TestCase("lock (list) { }")]
    [TestCase("using (node) { }")]
    [TestCase("int[] Read = array.Select(p => Compute(p)).ToArray();")]
    [TestCase("bool Read = flag && TryGive(out _);")]
    [TestCase("int Read = flag ? Compute(1) : 2;")]
    [TestCase("other?.Log();")]
    [TestCase("other.Log();")]
    [TestCase("string Read = $\"{Compute(1)}\";")]
    [TestCase("await Task.Yield();")]
    [TestCase("await RunAsync();")]
    [TestCase("Task Read = RunAsync(); await Read;")]
    public void TestCallCheck(string call)
    {
        string Source = $$"""
            {{Account}}
                /// <nothrow/>
                public int Slow { get { Log(); return 1; } set { Log(); } }

                /// <nothrow/>
                public int Limit { get; set; }

                /// <nothrow/>
                public int Compute(int value) { Log(); return value; }

                public void Pay() => throw new InvalidOperationException();

                public int PayAll() { Pay(); return 1; }

                /// <nothrow/>
                public void Give(out int value) { Log(); value = 1; }

                /// <nothrow/>
                public bool TryGive(out int value) { Log(); value = 1; return true; }

                /// <nothrow/>
                public async Task RunAsync() { await Task.Yield(); }

                public async Task TakeAsync(Account other, Node node, List<int> list, int[] array, Action action, bool flag)
                {
                    Balance = 77;
                    {{call}}
                    Balance = 88;
                }
            }

            public readonly struct Box
            {
                /// <nothrow/>
                public Box(int value) { Value = value; }

                /// <nothrow/>
                public int Value { get; }
            }

            public sealed record Node : IDisposable
            {
                /// <nothrow/>
                public int Value { get; init; }

                /// <nothrow/>
                public void Dispose() { }
            }
            """;

        TranslationResult Result = Translate(Source);
        string Text = GetText(Result).Replace("\r\n", "\n", StringComparison.Ordinal);
        int First = Text.IndexOf(" := 77;", StringComparison.Ordinal);
        int Last = Text.IndexOf(" := 88;", First, StringComparison.Ordinal);
        int Check = Text.IndexOf("assert forall x <- q_", First, StringComparison.Ordinal);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Check, Is.InRange(First, Last), Text[First..Last]);
        Assert.That(Text[First..Math.Max(First, Check)], Does.Not.Match(@"\b[mn]_[0-9a-f]{16}\("), "Nothing is called before the check.");
    }

    [Test]
    [Category("Contracts")]
    public void TestInheritance()
        => AssertVerifies("""
            #nullable enable
            namespace Sample;

            using System;
            using System.Diagnostics;

            /// <invariant condition="Count &gt;= 0">The count is not negative.</invariant>
            public abstract class Counter
            {
                /// <nothrow/>
                protected Counter()
                {
                    Notify();
                }

                /// <nothrow/>
                public int Count { get; private set; }

                /// <nothrow/>
                public virtual void Notify()
                {
                }

                /// <nothrow/>
                public void Increment()
                {
                    if (Count < int.MaxValue)
                    {
                        Count++;
                        Notify();
                    }
                }
            }

            /// <invariant condition="Name.Length &gt; 0 &amp;&amp; Total &gt;= 1">The name is not empty.</invariant>
            public sealed class NamedCounter : Counter
            {
                private int Total = 1;

                /// <precondition cref="ArgumentException" condition="name.Length &gt; 0">The name is not empty.</precondition>
                /// <nothrow/>
                public NamedCounter(string name)
                {
                    Name = name;
                }

                /// <nothrow/>
                public string Name { get; }

                /// <nothrow/>
                public override void Notify()
                {
                    Debug.Assert(Total >= 1);
                    Debug.Assert(Count >= 0);
                    Total = 2;
                }
            }
            """);

    [TestCase("Slot<int> other", true, TestName = "TestGenericClass")]
    [TestCase("Slot<T> other", false, TestName = "TestBrokenGenericClass")]
    [Category("Contracts")]
    public void TestGeneric(string parameter, bool isVerified)
    {
        string Value = isVerified ? "Used + 1" : "Used - 1";
        string Source = $$"""
            namespace Sample;

            using System.Diagnostics;

            /// <invariant condition="Used &gt;= 0 &amp;&amp; Used &lt;= Capacity">The slots are used in order.</invariant>
            public class Slot<T>
            {
                private int Used;

                /// <precondition cref="System.ArgumentOutOfRangeException" condition="capacity &gt;= 0">The capacity is not negative.</precondition>
                /// <nothrow/>
                public Slot(int capacity)
                {
                    Capacity = capacity;
                }

                /// <nothrow/>
                public Slot()
                    : this(4)
                {
                    Used = Capacity;
                }

                /// <nothrow/>
                public int Capacity { get; }

                /// <nothrow/>
                public void Add({{parameter}})
                {
                    if (other.Used < other.Capacity)
                        other.Used = other.{{Value}};

                    Log();
                    Debug.Assert(Used <= Capacity);
                }

                /// <nothrow/>
                public void Log()
                {
                }
            }
            """;

        if (isVerified)
            AssertVerifies(Source);
        else
            AssertDoesNotVerify(Source);
    }

    [Test]
    [Category("Contracts")]
    public void TestContractsOfOtherInstance()
        => AssertVerifies("""
            namespace Sample;

            using System;

            /// <invariant condition="Value &gt;= 1">The value is positive.</invariant>
            public class Cell
            {
                /// <nothrow/>
                public Cell(int value)
                {
                    Value = value > 0 ? value : 1;
                }

                /// <nothrow/>
                public int Value { get; internal set; }

                /// <nothrow/>
                public int Less => Value - 1;
            }

            public class User
            {
                /// <precondition cref="ArgumentException" condition="cell.Less &lt; 100">The cell is small.</precondition>
                /// <nothrow/>
                /// <postcondition condition="cell.Less &gt;= 0">The value is positive.</postcondition>
                public void Use(Cell cell)
                {
                    cell.Value = cell.Less + 1;

                    while (cell.Less > 50 && cell.Less < 60)
                        break;
                }
            }
            """);

    [Test]
    [Category("Contracts")]
    public void TestRecord()
        => AssertVerifies(GetRecordSource("Value + 1"));

    [Test]
    [Category("Contracts")]
    public void TestBrokenRecord()
        => AssertDoesNotVerify(GetRecordSource("-1"));

    [Test]
    [Category("Contracts")]
    public void TestAccessorPrecondition()
        => AssertDoesNotVerify("""
            namespace Sample;

            using System;

            /// <invariant condition="Level &lt; 100">The level is limited.</invariant>
            public class Tank
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="value &gt;= 10" accessor="set">The value is large.</precondition>
                /// <nothrow/>
                public int Level
                {
                    get;
                    private set;
                }

                /// <nothrow/>
                public void Reset()
                {
                    Level = 5;
                }
            }
            """);

    private static string GetRecordSource(string value)
        => $$"""
            namespace Sample;

            /// <invariant condition="Value &gt;= 0">The value is not negative.</invariant>
            public sealed record Cell
            {
                /// <nothrow/>
                public Cell()
                {
                }

                /// <nothrow/>
                public int Value { get; private set; }

                /// <nothrow/>
                public int Other { get; init; }

                /// <nothrow/>
                public Cell Next()
                {
                    if (Value < 100)
                        return this with { Value = {{value}}, Other = 3 };

                    return this with { Other = 4 };
                }
            }
            """;

    private static void AssertVerifies(string source)
    {
        TranslationResult Result = Translate(source);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, $"{Output}\n{GetText(Result)}");
    }

    private static void AssertDoesNotVerify(string source)
    {
        TranslationResult Result = Translate(source);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero, GetText(Result));
        Assert.That(Output, Does.Contain(AssertionError));
        Assert.That(Output, Does.Contain(" 1 error"));
    }

    private static string GetText(TranslationResult result)
        => string.Join("\n", result.DafnyFiles.Select(p => p.Content));

    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");
        return Result;
    }
}
