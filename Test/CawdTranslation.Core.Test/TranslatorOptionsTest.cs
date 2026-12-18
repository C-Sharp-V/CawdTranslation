namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using CSharpV.Cawd.Translation.Test;
using NUnit.Framework;

[TestFixture]
internal class TranslatorOptionsTest
{
    [Test]
    public void TestDefaults()
    {
        TranslatorOptions Options = new();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Options.DafnyVersion, Is.EqualTo("4.11.0"));
        Assert.That(Options.NativeIntegerSize, Is.EqualTo(NativeIntegerSize.Bits64));
        Assert.That(Options.Heartbeat, Is.Null);
    }

    [Test]
    public void TestSupportedValues()
    {
        const string DafnyVersion = "4.11.0";

        Action<int> Heartbeat = Ignore;
        TranslatorOptions Options = new() { DafnyVersion = DafnyVersion, NativeIntegerSize = NativeIntegerSize.Bits32, Heartbeat = Heartbeat };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Options.DafnyVersion, Is.EqualTo(DafnyVersion));
        Assert.That(Options.NativeIntegerSize, Is.EqualTo(NativeIntegerSize.Bits32));
        Assert.That(Options.Heartbeat, Is.SameAs(Heartbeat));

        static void Ignore(int percentage)
        {
        }
    }

    [Test]
    public void TestUnsupportedDafnyVersion()
        => Assert.That(() => new TranslatorOptions { DafnyVersion = "4.10.0" },
                       Throws.TypeOf<NotSupportedException>().With.Message.EqualTo("Dafny version 4.10.0 is not supported: the translation library only supports version 4.11.0."));

    [Test]
    public void TestNullDafnyVersion()
    {
        string NullVersion = Sample.CreateNull<string>();

        Assert.That(() => new TranslatorOptions { DafnyVersion = NullVersion },
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("value"));
    }

    [Test]
    public void TestUndefinedNativeIntegerSize()
        => Assert.That(() => new TranslatorOptions { NativeIntegerSize = (NativeIntegerSize)2 },
                       Throws.TypeOf<ArgumentOutOfRangeException>().With.Message.StartsWith("The value is not a native integer size."));
}
