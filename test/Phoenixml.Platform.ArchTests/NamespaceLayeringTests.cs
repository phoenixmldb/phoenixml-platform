using NetArchTest.Rules;
using Xunit;

namespace Phoenixml.Platform.ArchTests;

// Phoenixml.Platform is the UI-independent dependency boundary. Avalonia-owned
// controls live in Phoenixml.Platform.Avalonia so Goo and other shells can consume
// the model, hosting, and Workbench layers without a UI framework dependency.
public class NamespaceLayeringTests
{
    private static readonly System.Reflection.Assembly PlatformAssembly =
        typeof(Phoenixml.Platform.Abstractions.Documents.IDocument).Assembly;

    [Fact]
    public void AbstractionsHasNoOutwardDependencies()
    {
        // Abstractions can depend on Abstractions (any sub-namespace) and BCL only —
        // never on Documents, Shell, Hosting, Editing, etc.
        var result = Types.InAssembly(PlatformAssembly)
            .That()
            .ResideInNamespace("Phoenixml.Platform.Abstractions")
            .ShouldNot()
            .HaveDependencyOnAny(
                "Phoenixml.Platform.Documents",
                "Phoenixml.Platform.Shell",
                "Phoenixml.Platform.Hosting",
                "Phoenixml.Platform.Editing",
                "Phoenixml.Platform.Account",     // implementation namespace, distinct from Abstractions.Account
                "Phoenixml.Platform.Connections",
                "Phoenixml.Platform.Diagnostics",
                "Phoenixml.Platform.Theming"
            )
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Abstractions namespace must not depend on any implementation namespace. " +
            "Failures: " + string.Join(", ",
                result.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void DocumentsDependsOnlyOnAbstractions()
    {
        var result = Types.InAssembly(PlatformAssembly)
            .That()
            .ResideInNamespace("Phoenixml.Platform.Documents")
            .ShouldNot()
            .HaveDependencyOnAny(
                "Phoenixml.Platform.Shell",
                "Phoenixml.Platform.Hosting",
                "Phoenixml.Platform.Editing",
                "Phoenixml.Platform.Connections"
            )
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Documents may only depend on Abstractions (and BCL). Failures: " +
            string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void AbstractionsHasNoUiDependencies()
    {
        var result = Types.InAssembly(PlatformAssembly)
            .That()
            .ResideInNamespace("Phoenixml.Platform.Abstractions")
            .ShouldNot()
            .HaveDependencyOnAny("Avalonia", "System.Reactive")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Abstractions namespace must remain UI-free. Failures: " +
            string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void PlatformAssemblyHasNoAvaloniaReference()
    {
        var references = PlatformAssembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.DoesNotContain(references, name =>
            name?.StartsWith("Avalonia", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void NoSystemReactiveReferenceInTheLibrary()
    {
        // Per §3.1: events use Action<T>, not IObservable<T>. Catches accidental imports.
        var result = Types.InAssembly(PlatformAssembly)
            .ShouldNot()
            .HaveDependencyOn("System.Reactive")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Phoenixml.Platform must not depend on System.Reactive. " +
            "Failures: " + string.Join(", ",
                result.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void PlatformDoesNotDependOnEditorXml()
    {
        var result = Types.InAssembly(PlatformAssembly)
            .ShouldNot()
            .HaveDependencyOn("Phoenixml.Platform.Editor.Xml")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Phoenixml.Platform must not depend on Editor.Xml — vocabulary bindings depend on the foundation, not the other way. Failures: " +
            string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>()));
    }
}
