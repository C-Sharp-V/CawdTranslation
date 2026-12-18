namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate asynchronous code, as synchronous code, and verify it with Dafny.
[TestFixture]
[Category("Features")]
internal class AsynchronousEndToEndTest
{
    [Test]
    public void TestAwaitedCalls()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Threading.Tasks;

            public class Counter
            {
                private int count;

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 0"/>
                public async Task<int> NextAsync()
                {
                    await Task.Yield();
                    count = count >= 0 && count < 1000 ? count + 1 : 0;
                    return count;
                }

                /// <nothrow/>
                public Task<int> ForwardAsync() => NextAsync();

                /// <nothrow/>
                /// <postcondition condition="result == 3"/>
                public Task<int> ConstantAsync() => Task.FromResult(3);

                /// <nothrow/>
                public Task NothingAsync() => Task.CompletedTask;

                // The postconditions on the results hold after an immediate await, and after the await of a task variable.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public async Task<bool> CheckAsync()
                {
                    int First = await NextAsync();
                    Task<int> Second = NextAsync();
                    int Third = await NextAsync().ConfigureAwait(false);
                    Task<int> Fourth = ConstantAsync();
                    var Fifth = NothingAsync();
                    await Task.WhenAll(Fifth, ForwardAsync());
                    await Task.Delay(10);
                    int Value = await Second;
                    await NothingAsync();
                    return First >= 0 && Value >= 0 && Third >= 0 && await Fourth == 3;
                }
            }
            """;

        AssertVerifies(Source, "Counter");
    }

    [Test]
    public void TestThrowingTasks()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Threading.Tasks;

            public class Worker
            {
                public async Task<int> FailAsync(int value)
                {
                    await Task.Yield();

                    if (value < 0)
                        throw new InvalidOperationException();

                    return value;
                }

                // The exception of a task variable is thrown at its await, which the catch clause handles.
                /// <nothrow/>
                public async Task<int> RecoverAsync(int value)
                {
                    try
                    {
                        Task<int> Pending = FailAsync(value);
                        int Other = await FailAsync(1);
                        return await Pending + 0 * Other;
                    }
                    catch (Exception)
                    {
                        return 0;
                    }
                }
            }
            """;

        AssertVerifies(Source, "Worker");
    }

    [Test]
    public void TestFrameworkAsyncMethods()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.IO;
            using System.Threading.Tasks;

            public static class Copier
            {
                // The async methods of Stream and TextReader are declared with their result types.
                public static async Task<string> ReadAsync(TextReader reader, Stream stream)
                {
                    await stream.FlushAsync();
                    string? Line = await reader.ReadLineAsync();

                    await using (stream)
                    {
                    }

                    return Line ?? string.Empty;
                }
            }
            """;

        AssertVerifies(Source, "Copier");
    }

    [Test]
    public void TestOverriddenAsyncMethod()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.IO;
            using System.Threading;
            using System.Threading.Tasks;

            // ReadAsync overrides a framework method that returns Task<int>, declared with the result type int.
            public sealed class EmptyStream : Stream
            {
                public override bool CanRead => true;

                public override bool CanSeek => false;

                public override bool CanWrite => false;

                public override long Length => 0;

                public override long Position { get => 0; set { } }

                public override void Flush() { }

                public override int Read(byte[] buffer, int offset, int count) => 0;

                public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                {
                    await Task.Yield();
                    return 0;
                }

                public override long Seek(long offset, SeekOrigin origin) => 0;

                public override void SetLength(long value) { }

                public override void Write(byte[] buffer, int offset, int count) { }
            }
            """;

        AssertVerifies(Source, "Empty");
    }

    [Test]
    public void TestDeferredStateUnknown()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Threading.Tasks;

            public class Flag
            {
                public bool IsSet;

                /// <nothrow/>
                /// <postcondition condition="IsSet"/>
                public async Task SetAsync()
                {
                    await Task.Yield();
                    IsSet = true;
                }

                // The postcondition of SetAsync on a field is forgotten at the await of a task variable.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public async Task<bool> CheckAsync()
                {
                    Task Pending = SetAsync();
                    await Pending;
                    return IsSet;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Flag", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a postcondition could not be proved"));
    }

    [Test]
    public void TestImmediateStateKnown()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Threading.Tasks;

            public class Flag
            {
                public bool IsSet;

                /// <nothrow/>
                /// <postcondition condition="IsSet"/>
                public async Task SetAsync()
                {
                    await Task.Yield();
                    IsSet = true;
                }

                // The postcondition of SetAsync on a field holds after an immediate await, which is the call.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public async Task<bool> CheckAsync()
                {
                    await SetAsync();
                    return IsSet;
                }
            }
            """;

        AssertVerifies(Source, "Flag");
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
