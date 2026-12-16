// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Benchmark.Selection;

/// <summary>A product, extension, or benchmark filter that matches nothing or names something unknown.</summary>
internal sealed class BenchmarkSelectionException(string message) : Exception(message);
