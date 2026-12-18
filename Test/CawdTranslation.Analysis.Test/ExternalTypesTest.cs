namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using NUnit.Framework;

[TestFixture]
internal class ExternalTypesTest
{
    [Test]
    public void TestNoAssembly()
    {
        FrameworkDescription Framework = TestFramework.CreateDescription();
        ExternalTypes Externals = new(Framework, new SourceCompilations([Sample.CreateCompilation()]), isBuildingFramework: false);

        bool IsExternal = Externals.TryGetExternalContractVersion(assembly: null, out Version? ContractVersion);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsExternal, Is.False);
        Assert.That(ContractVersion, Is.Null);
    }
}
