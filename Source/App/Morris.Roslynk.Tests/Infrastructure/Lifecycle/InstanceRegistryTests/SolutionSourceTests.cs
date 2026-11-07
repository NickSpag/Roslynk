using Microsoft.CodeAnalysis.MSBuild;
using Morris.Roslynk.Infrastructure.Lifecycle;
using Morris.Roslynk.Infrastructure.Workspaces;

namespace Morris.Roslynk.Tests.Infrastructure.Lifecycle.InstanceRegistryTests;

/// <summary>
/// Every load an <see cref="InstanceRegistry"/> starts, the first and every rebuild, tries its solution sources in
/// order before the compiler argument cache and MSBuild.
/// </summary>
public class SolutionSourceTests
{
	[Fact]
	public async Task WhenASourceProducesTheSolution_ThenTheInstanceServesItAndNamesTheSource()
	{
		var source = new RecordingSource("first", LoadThroughMSBuildAsync);
		using var subject = new InstanceRegistry(sources: [source, new RecordingSource("second", LoadThroughMSBuildAsync)]);

		RoslynInstance instance = await subject.GetOrAddAsync(TestSolutions.CreateScratchSimpleSolution());

		Assert.Equal("first", instance.Workspace?.LoadedBy);
		Assert.Equal(1, source.Calls);
		Assert.NotEmpty(instance.CurrentModel.Solution!.Projects);
	}

	[Fact]
	public async Task WhenEverySourceDeclines_ThenTheSolutionLoadsThroughMSBuild()
	{
		var source = new RecordingSource("declines", _ => Task.FromResult(SolutionSourceResult.NotLoaded("not mine")));
		using var subject = new InstanceRegistry(sources: [source]);

		RoslynInstance instance = await subject.GetOrAddAsync(TestSolutions.CreateScratchSimpleSolution());

		Assert.Equal(SolutionWorkspace.LoadedByMSBuild, instance.Workspace?.LoadedBy);
		Assert.Equal(1, source.Calls);
		Assert.DoesNotContain(instance.Workspace!.LoadDiagnostics, d => d.Contains("not mine", StringComparison.Ordinal));
	}

	[Fact]
	public async Task WhenASourceThrows_ThenTheNextOneLoadsAndTheFailureIsALoadDiagnostic()
	{
		var broken = new RecordingSource("broken", _ => throw new InvalidOperationException("boom"));
		using var subject = new InstanceRegistry(sources: [broken, new RecordingSource("works", LoadThroughMSBuildAsync)]);

		RoslynInstance instance = await subject.GetOrAddAsync(TestSolutions.CreateScratchSimpleSolution());

		Assert.Equal("works", instance.Workspace?.LoadedBy);
		Assert.Contains("the broken solution source failed: boom", instance.Workspace!.LoadDiagnostics);
	}

	[Fact]
	public async Task WhenADirtyInstanceIsRebuilt_ThenTheSourceIsAskedAgain()
	{
		var source = new RecordingSource("rebuilds", LoadThroughMSBuildAsync);
		using var subject = new InstanceRegistry(sources: [source]);
		string solutionPath = TestSolutions.CreateScratchSimpleSolution();
		RoslynInstance instance = await subject.GetOrBeginAsync(solutionPath);
		await instance.WaitUntilReadyAsync();
		SolutionWorkspace first = instance.Workspace!;

		instance.MarkDirty();
		await subject.GetOrBeginAsync(solutionPath);

		Assert.Equal(2, source.Calls);
		Assert.NotSame(first, instance.Workspace);
		Assert.Equal("rebuilds", instance.Workspace?.LoadedBy);
	}

	private static async Task<SolutionSourceResult> LoadThroughMSBuildAsync(string solutionPath)
	{
		MsBuildRegistrar.EnsureRegistered();
		MSBuildWorkspace workspace = MSBuildWorkspace.Create();
		return SolutionSourceResult.Loaded(workspace, await workspace.OpenSolutionAsync(solutionPath));
	}

	private sealed class RecordingSource(string name, Func<string, Task<SolutionSourceResult>> load) : ISolutionSource
	{
		private int CallCount;

		public int Calls => Volatile.Read(ref CallCount);

		public string Name => name;

		public Task<SolutionSourceResult> TryLoadAsync(string solutionPath, CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref CallCount);
			return load(solutionPath);
		}
	}
}
