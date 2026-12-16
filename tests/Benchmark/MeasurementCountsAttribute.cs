// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Benchmark;

/// <summary>
/// Default warmup and measured iteration counts for a command benchmark class.
/// </summary>
/// <remarks>
/// Use this instead of BenchmarkDotNet's <c>[WarmupCount]</c> and <c>[IterationCount]</c>. BenchmarkDotNet
/// applies class attributes after the runner's configuration, so those attributes could never be
/// overridden; <see cref="BenchmarkConfigFactory"/> turns this attribute into a runner job setting that
/// <c>--warmup-count</c>/<c>--iteration-count</c> can replace. A derived class's attribute replaces its base's.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class MeasurementCountsAttribute : Attribute
{
    public MeasurementCountsAttribute(int warmupCount, int iterationCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(warmupCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterationCount);
        WarmupCount = warmupCount;
        IterationCount = iterationCount;
    }

    public int WarmupCount { get; }

    public int IterationCount { get; }
}
