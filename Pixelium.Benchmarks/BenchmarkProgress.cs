using System.Diagnostics;
using BenchmarkDotNet.EventProcessors;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

internal sealed class BenchmarkProgress : EventProcessor
{
	private const int BarWidth = 24;
	private long started;
	private int completed;
	private int total;

	public override void OnStartRunBenchmarksInType(Type type, IReadOnlyList<BenchmarkCase> benchmarks)
	{
		started = Stopwatch.GetTimestamp();
		completed = 0;
		total = benchmarks.Count;
		if (total > 0)
			WriteProgress();
	}

	public override void OnEndRunBenchmark(BenchmarkCase benchmarkCase, BenchmarkReport report)
	{
		completed++;
		WriteProgress();
	}

	private void WriteProgress()
	{
		int filled = completed * BarWidth / total;
		string bar = new string('#', filled) + new string('-', BarWidth - filled);
		double percent = 100.0 * completed / total;
		string eta = "calculating";

		if (completed > 0)
		{
			double secondsPerCase = Stopwatch.GetElapsedTime(started).TotalSeconds / completed;
			var remaining = TimeSpan.FromSeconds(Math.Ceiling(secondsPerCase * (total - completed)));
			eta = $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
		}

		Console.WriteLine($"Progress [{bar}] {completed}/{total} ({percent:F0}%) | Est. remaining: {eta}");
	}
}
