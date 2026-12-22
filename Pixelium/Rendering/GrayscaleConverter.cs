using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Pixelium.Rendering;

internal sealed unsafe class GrayscaleConverter : IDisposable
{
	private readonly Worker[] workers;

	internal GrayscaleConverter(int threads)
	{
		workers = new Worker[threads - 1];
		try
		{
			for (int i = 0; i < workers.Length; i++)
				workers[i] = new Worker();
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	internal void Convert(ReadOnlySpan<byte> source, Span<byte> destination)
	{
		if (workers.Length == 0)
		{
			ConvertPixels(source, destination);
			return;
		}

		fixed (byte* input = source, output = destination)
		{
			int chunk = source.Length / (workers.Length + 1);
			for (int i = 0; i < workers.Length; i++)
				workers[i].Schedule(input + i * chunk, output + i * chunk * 4, chunk);

			int offset = workers.Length * chunk;
			try
			{
				ConvertPixels(source[offset..], destination[(offset * 4)..]);
			}
			finally
			{
				foreach (Worker worker in workers)
					worker.Wait();
			}
		}
	}

	private static void ConvertPixels(ReadOnlySpan<byte> source, Span<byte> destination)
	{
		int i = 0;
		if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
		{
			Span<uint> packed = MemoryMarshal.Cast<byte, uint>(destination);
			ref byte input = ref MemoryMarshal.GetReference(source);
			ref uint output = ref MemoryMarshal.GetReference(packed);
			for (; i <= source.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
			{
				Vector128<byte> samples = Vector128.LoadUnsafe(ref input, (nuint)i);
				var (low, high) = Vector128.Widen(samples);
				StoreGray(Vector128.WidenLower(low), ref output, i);
				StoreGray(Vector128.WidenUpper(low), ref output, i + 4);
				StoreGray(Vector128.WidenLower(high), ref output, i + 8);
				StoreGray(Vector128.WidenUpper(high), ref output, i + 12);
			}
		}

		for (; i < source.Length; i++)
		{
			int offset = 4 * i;
			destination[offset] = source[i];
			destination[offset + 1] = source[i];
			destination[offset + 2] = source[i];
			destination[offset + 3] = 255;
		}
	}

	private static void StoreGray(Vector128<uint> value, ref uint output, int offset)
	{
		var rgba = value | (value << 8) | (value << 16) | Vector128.Create(0xff000000u);
		rgba.StoreUnsafe(ref output, (nuint)offset);
	}

	public void Dispose()
	{
		foreach (Worker? worker in workers)
			worker?.Dispose();
	}

	private sealed class Worker : IDisposable
	{
		private readonly AutoResetEvent work = new(false);
		private readonly AutoResetEvent done = new(false);
		private readonly Thread thread;
		private byte* input;
		private byte* output;
		private int length;
		private bool disposed;

		internal Worker()
		{
			thread = new Thread(Run) { IsBackground = true, Name = "Pixelium grayscale conversion" };
			thread.Start();
		}

		internal void Schedule(byte* input, byte* output, int length)
		{
			this.input = input;
			this.output = output;
			this.length = length;
			work.Set();
		}

		internal void Wait() => done.WaitOne();

		private void Run()
		{
			while (work.WaitOne())
			{
				if (disposed)
					return;
				ConvertPixels(new ReadOnlySpan<byte>(input, length), new Span<byte>(output, length * 4));
				done.Set();
			}
		}

		public void Dispose()
		{
			if (disposed)
				return;
			disposed = true;
			work.Set();
			thread.Join();
			work.Dispose();
			done.Dispose();
		}
	}
}
