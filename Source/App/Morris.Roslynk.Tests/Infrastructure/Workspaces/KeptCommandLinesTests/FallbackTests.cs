using Microsoft.CodeAnalysis;
using Morris.Roslynk.Infrastructure.Workspaces;

namespace Morris.Roslynk.Tests.Infrastructure.Workspaces.KeptCommandLinesTests;

/// <summary>
/// A kept command line is used only while it still describes its project; otherwise the source declines and the
/// solution loads the usual way.
/// </summary>
public class FallbackTests
{
	[Fact]
	public async Task WhenEveryProjectKeptItsCommandLine_ThenTheSourceLoadsTheSolution()
	{
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();

		using SolutionWorkspace subject = await SolutionWorkspace.LoadAsync(solutionPath, [new KeptCommandLineSource()]);

		Assert.Equal("kept-command-lines", subject.LoadedBy);
		Project app = Assert.Single(subject.Solution.Projects, p => p.Name == "App");
		ProjectReference reference = Assert.Single(app.ProjectReferences);
		Assert.Equal("Lib(net10.0)", subject.Solution.GetProject(reference.ProjectId)?.Name);
	}

	[Fact]
	public async Task WhenNoProjectKeptItsCommandLine_ThenTheSolutionLoadsThroughMSBuild()
	{
		using SolutionWorkspace subject = await SolutionWorkspace.LoadAsync(TestSolutions.CreateScratchSimpleSolution(), [new KeptCommandLineSource()]);

		Assert.Equal(SolutionWorkspace.LoadedByMSBuild, subject.LoadedBy);
		Assert.Single(subject.Solution.Projects);
	}

	[Fact]
	public void WhenOneProjectHasNoCommandLine_ThenNothingIsLoadedFromThem()
	{
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		foreach (string file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(solutionPath)!, "App", "obj"), "*" + KeptCommandLines.FileSuffix, SearchOption.AllDirectories))
			File.Delete(file);

		AssertFallsBack(solutionPath, "App.csproj has no kept compiler command line");
	}

	[Fact]
	public void WhenAProjectFileChangesAfterTheBuild_ThenNothingIsLoadedFromThem()
	{
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		Touch(Path.Combine(Path.GetDirectoryName(solutionPath)!, "Lib", "Lib.csproj"));

		AssertFallsBack(solutionPath, "Lib.csproj changed after its command line was kept");
	}

	[Fact]
	public void WhenAProjectIsCompiledAgainWithoutKeepingItsCommandLine_ThenNothingIsLoadedFromThem()
	{
		// A build without the target recompiles (an option changed, say) and leaves the old command line behind.
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		Touch(Path.Combine(Path.GetDirectoryName(solutionPath)!, "App", "obj", "Debug", "net10.0", "App.dll"));

		AssertFallsBack(solutionPath, "App.csproj was compiled after its command line was kept");
	}

	[Fact]
	public void WhenASourceFileIsAddedAfterTheBuild_ThenNothingIsLoadedFromThem()
	{
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		string added = Path.Combine(Path.GetDirectoryName(solutionPath)!, "Lib", "Farewell.cs");
		File.WriteAllText(added, "namespace Linked.Library;\n\npublic static class Farewell;\n");
		Touch(added);

		AssertFallsBack(solutionPath, "Farewell.cs was added to Lib.csproj after its command line was kept");
	}

	[Fact]
	public void WhenAnEditedSourceFileIsNewerThanTheBuild_ThenTheCommandLinesAreStillUsed()
	{
		// An edit changes a document's text, which the workspace reads from disk; it does not change the project.
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		Touch(Path.Combine(Path.GetDirectoryName(solutionPath)!, "Lib", "Greeter.cs"));

		using var workspace = new AdhocWorkspace();
		Assert.NotNull(KeptCommandLines.TryLoad(workspace, solutionPath, out string reason));
		Assert.Equal("", reason);
	}

	[Fact]
	public void WhenAListedSourceFileIsDeleted_ThenNothingIsLoadedFromThem()
	{
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		File.Delete(Path.Combine(Path.GetDirectoryName(solutionPath)!, "Lib", "Greeter.cs"));

		AssertFallsBack(solutionPath, "Greeter.cs in Lib.csproj was deleted after its command line was kept");
	}

	private static void AssertFallsBack(string solutionPath, string expectedReason)
	{
		using var workspace = new AdhocWorkspace();

		Solution? solution = KeptCommandLines.TryLoad(workspace, solutionPath, out string reason);

		Assert.Null(solution);
		Assert.Equal(expectedReason, reason);
	}

	/// <summary>Moves a file's time past everything the build wrote.</summary>
	private static void Touch(string path) => File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
}
