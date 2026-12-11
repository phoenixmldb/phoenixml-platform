using Phoenixml.Editor.Transform;
using Xunit;

namespace Phoenixml.Editor.Tests.Transform;

public class XQueryExecutionServiceTests
{
    [Fact]
    public async Task DirectoryPopulatesDefaultCollectionRecursively()
    {
        var dir = Directory.CreateTempSubdirectory("phx-xquery-directory");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "nested"));
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "one.xml"), "<book><title>One</title></book>", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "nested", "two.xml"), "<book><title>Two</title></book>", TestContext.Current.CancellationToken);
            var result = await XQueryExecutionService.RunAsync(
                """string-join(collection()//title, ",")""",
                dir.FullName,
                directory: true,
                queryUri: null,
                TestContext.Current.CancellationToken);

            Assert.True(result.Success, result.Error);
            Assert.Equal(2, result.InputCount);
            Assert.Equal("Two,One", result.Output);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public async Task FileRemainsTheContextItemAndExternalInput()
    {
        var dir = Directory.CreateTempSubdirectory("phx-xquery-file");
        try
        {
            var path = Path.Combine(dir.FullName, "one.xml");
            await File.WriteAllTextAsync(path, "<book><title>One</title></book>", TestContext.Current.CancellationToken);
            var result = await XQueryExecutionService.RunAsync(
                """declare variable $input external; concat($input/book/title, ":", ./book/title)""",
                path,
                directory: false,
                queryUri: null,
                TestContext.Current.CancellationToken);

            Assert.True(result.Success, result.Error);
            Assert.Equal(1, result.InputCount);
            Assert.Equal("One:One", result.Output);
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
