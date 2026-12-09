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
		Assert.Equal("Lib", subject.Solution.GetProject(reference.ProjectId)?.Name);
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
		Touch(Path.Combine(Path.GetDirectoryName(KeptCommandLineOf(solutionPath, "App"))!, "App.dll"));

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
	public void WhenAnEarlierTargetFrameworksBuildIsLeftBehind_ThenItsCommandLineIsNotRead()
	{
		// A checkout that moves between commits either side of a framework upgrade keeps the earlier framework's
		// folder under obj/, with a command line older than the project file that replaced its framework.
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		string current = Path.GetDirectoryName(KeptCommandLineOf(solutionPath, "App"))!;
		string earlier = Path.Combine(Path.GetDirectoryName(current)!, "net8.0");
		Directory.CreateDirectory(earlier);
		foreach (string file in Directory.GetFiles(current))
		{
			string copy = Path.Combine(earlier, Path.GetFileName(file));
			File.Copy(file, copy);
			File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddDays(-30));
		}

		using var workspace = new AdhocWorkspace();
		Solution? solution = KeptCommandLines.TryLoad(workspace, solutionPath, out string reason);

		Assert.Equal("", reason);
		Project app = Assert.Single(solution!.Projects, p => p.FilePath!.EndsWith("App.csproj", StringComparison.Ordinal));
		Assert.Equal("App", app.Name);
	}

	[Fact]
	public void WhenATargetFrameworkHasNoCommandLine_ThenNothingIsLoadedFromThem()
	{
		// The restore records a second target framework that no build has kept a command line for; loading the one
		// that was kept would leave the solution without the other framework's project.
		string solutionPath = TestSolutions.CreateScratchLinkedSolutionKeepingCommandLines();
		string assets = Path.Combine(Path.GetDirectoryName(solutionPath)!, "Lib", "obj", "project.assets.json");
		var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(assets))!;
		json["project"]!["frameworks"]!["net8.0"] = new System.Text.Json.Nodes.JsonObject { ["targetAlias"] = "net8.0" };
		File.WriteAllText(assets, json.ToJsonString());

		AssertFallsBack(solutionPath, "Lib.csproj has no kept compiler command line for net8.0");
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

	/// <summary>The one command line a build kept for a project of the solution.</summary>
	private static string KeptCommandLineOf(string solutionPath, string project) =>
		Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(solutionPath)!, project, "obj"), "*" + KeptCommandLines.FileSuffix, SearchOption.AllDirectories));

	/// <summary>Moves a file's time past everything the build wrote.</summary>
	private static void Touch(string path) => File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
}
