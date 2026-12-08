using System.Runtime.ExceptionServices;

namespace CppSpy.Core;

internal static class OrderedParallel
{
    private const int BatchSize = 256;

    public static void Run<TLocal, TResult>(int count, Func<TLocal> createLocal, Func<TLocal, int, TResult> make, Action<int, TResult> use, CancellationToken cancellationToken = default)
    {
        using var locals = new ThreadLocal<TLocal>(createLocal);
        var options = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount) };
        for (int start = 0; start < count; start += BatchSize)
        {
            int first = start;
            var results = new TResult[Math.Min(BatchSize, count - start)];
            try
            {
                Parallel.For(0, results.Length, options, i => results[i] = make(locals.Value!, first + i));
            }
            catch (AggregateException exception)
            {
                ExceptionDispatchInfo.Throw(exception.InnerExceptions[0]);
            }
            for (int i = 0; i < results.Length; i++) use(first + i, results[i]);
        }
    }
}
