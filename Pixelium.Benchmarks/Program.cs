using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Running;

#if DEBUG
Console.Error.WriteLine("Run the benchmarks in Release mode.");
return 1;
#else
try
{
	var availableBackends = new Dictionary<RenderBackend, bool>();
	foreach (var backend in Enum.GetValues<RenderBackend>())
	{
		if (BenchmarkDisplay.CanUse(backend, out bool supports8K))
			availableBackends.Add(backend, supports8K);
	}

	bool hasCuda = availableBackends.ContainsKey(RenderBackend.OpenGL) && BenchmarkDisplay.CanUseCuda();
	var config = ManualConfig.Create(DefaultConfig.Instance)
		.AddEventProcessor(new BenchmarkProgress())
		.AddFilter(new SimpleFilter(benchmark =>
		{
			bool isCuda = benchmark.Descriptor.Type == typeof(CudaRenderingBenchmarks);
			var backend = isCuda
				? RenderBackend.OpenGL
				: (RenderBackend)benchmark.Parameters[nameof(RenderingBenchmarks.Backend)];
			bool is8K = benchmark.Parameters.Items.Any(parameter => parameter.Value is FrameSize.UltraHd8K);
			return (!isCuda || hasCuda) && availableBackends.TryGetValue(backend, out bool supports8K) &&
				(!is8K || supports8K);
		}));

	if (!hasCuda)
		Console.WriteLine("CUDA/OpenGL interoperability unavailable. CUDA benchmarks will be skipped.");
	if (!availableBackends.Any(backend => backend.Key != RenderBackend.OffscreenSoftware && backend.Value))
		Console.WriteLine("An 8K desktop is unavailable. The 8K benchmarks will use offscreen software.");

	if (args.Length == 0)
		args = ["--filter", "*"];

	var summaries = BenchmarkSwitcher.FromAssembly(typeof(RenderingBenchmarks).Assembly).Run(args, config);
	return summaries.Any(summary => summary.HasCriticalValidationErrors ||
		summary.Reports.Any(report => !report.Success)) ? 1 : 0;
}
catch (Exception error)
{
	Console.Error.WriteLine(error);
	return 1;
}
#endif
