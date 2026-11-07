using Microsoft.CodeAnalysis;

namespace Morris.Roslynk.Infrastructure.Workspaces;

/// <summary>
/// A way to produce a solution without a design-time build, tried before Roslynk's own compiler argument cache
/// and MSBuild on every load and reload. A source that cannot describe the solution as MSBuild would returns null,
/// and the next one is tried. Whatever a source returns is completed like any other load (analyzers moved to the
/// shadow-copying loader, Razor's generated documents added), and is then watched and edited as usual, so a source
/// must describe every project as <see cref="Microsoft.CodeAnalysis.MSBuild.MSBuildWorkspace"/> would.
/// </summary>
public interface ISolutionSource
{
	/// <summary>A short name for the source, reported as <see cref="SolutionWorkspace.LoadedBy"/> and on the load's trace span.</summary>
	string Name { get; }

	/// <summary>
	/// The solution at <paramref name="solutionPath"/>, or <see cref="SolutionSourceResult.NotLoaded"/> with the reason
	/// it should load another way. An exception other than cancellation is treated like not loaded: its message is
	/// kept as a load diagnostic and the next source is tried.
	/// </summary>
	Task<SolutionSourceResult> TryLoadAsync(string solutionPath, CancellationToken cancellationToken);
}

/// <summary>
/// What an <see cref="ISolutionSource"/> produced: a solution in the workspace it was created in (which the load then
/// owns and disposes), with the failures and restore warnings its load should report; or no solution and why.
/// </summary>
public sealed record SolutionSourceResult(
	Workspace? Workspace,
	Solution? Solution,
	IReadOnlyList<string> LoadDiagnostics,
	IReadOnlyList<string> LoadWarnings,
	string Reason)
{
	public static SolutionSourceResult Loaded(Workspace workspace, Solution solution, IReadOnlyList<string>? loadDiagnostics = null, IReadOnlyList<string>? loadWarnings = null) =>
		new(workspace, solution, loadDiagnostics ?? [], loadWarnings ?? [], "");

	public static SolutionSourceResult NotLoaded(string reason) => new(null, null, [], [], reason);
}
