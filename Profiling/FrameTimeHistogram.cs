using System;
using System.Collections.Generic;

namespace ModProfiler.Profiling
{
    internal sealed class FrameTimeHistogram
    {
        internal const float FineStepMs = 0.5f;
        internal const float FineLimitMs = 100f;
        internal const float CoarseStepMs = 10f;
        internal const float CoarseLimitMs = 2000f;
        private const int FineBuckets = 200;
        private const int CoarseBuckets = 190;
        internal const int BucketCount = FineBuckets + CoarseBuckets + 1;
        internal static readonly float[] OverThresholdsMs = { 33f, 50f, 100f };
        internal sealed class Mark
        {
            internal int[] Counts;
            internal long Frames;
            internal long[] Over;
        }
        internal struct Summary
        {
            internal long Frames;
            internal double P50Ms;
            internal double P95Ms;
            internal double P99Ms;
            internal double P999Ms;
            internal double MaxMs;
            internal long[] Over;
        }

        private readonly int[] counts = new int[BucketCount];
        private readonly long[] over = new long[3];
        private long frames;
        private float max;
        private float maxSinceBegin;
        private readonly List<KeyValuePair<int, float>> stretchMax = new List<KeyValuePair<int, float>>();
        private Mark baseline;
        private int baselineIndex;

        internal long Frames => frames;

        internal void Record(float ms)
        {
            if (float.IsNaN(ms) || ms < 0f)
                return;
            counts[Bucket(ms)]++;
            frames++;
            for (int i = 0; i < over.Length; i++)
            {
                if (ms > OverThresholdsMs[i])
                    over[i]++;
            }
            if (ms > max)
                max = ms;
            if (ms > maxSinceBegin)
                maxSinceBegin = ms;
        }
        internal void Reset()
        {
            Array.Clear(counts, 0, counts.Length);
            Array.Clear(over, 0, over.Length);
            frames = 0;
            max = 0f;
            maxSinceBegin = 0f;
            stretchMax.Clear();
            baseline = null;
            baselineIndex = 0;
        }
        internal Mark Begin(int index, out Summary total, out Summary interval)
        {
            stretchMax.Add(new KeyValuePair<int, float>(index, maxSinceBegin));
            maxSinceBegin = 0f;

            var mark = new Mark { Counts = (int[])counts.Clone(), Frames = frames, Over = (long[])over.Clone() };
            total = Summarize(counts, frames, (long[])over.Clone(), max);

            float intervalMax = 0f;
            for (int i = 0; i < stretchMax.Count; i++)
            {
                if (stretchMax[i].Key > baselineIndex && stretchMax[i].Value > intervalMax)
                    intervalMax = stretchMax[i].Value;
            }
            if (baseline == null)
            {
                interval = total;
            }
            else
            {
                var diff = new int[BucketCount];
                for (int i = 0; i < BucketCount; i++)
                    diff[i] = counts[i] - baseline.Counts[i];
                var overDiff = new long[over.Length];
                for (int i = 0; i < over.Length; i++)
                    overDiff[i] = over[i] - baseline.Over[i];
                interval = Summarize(diff, frames - baseline.Frames, overDiff, intervalMax);
            }
            return mark;
        }
        internal void Commit(int index, Mark mark)
        {
            baseline = mark;
            baselineIndex = index;
            stretchMax.RemoveAll(s => s.Key <= index);
        }

        internal static int Bucket(float ms)
        {
            if (ms < FineLimitMs)
                return (int)(ms / FineStepMs);
            if (ms < CoarseLimitMs)
                return FineBuckets + (int)((ms - FineLimitMs) / CoarseStepMs);
            return BucketCount - 1;
        }

        internal static float LowerEdge(int bucket) =>
            bucket < FineBuckets ? bucket * FineStepMs
            : bucket < BucketCount - 1 ? FineLimitMs + (bucket - FineBuckets) * CoarseStepMs
            : CoarseLimitMs;

        internal static Summary Summarize(int[] buckets, long n, long[] overCounts, float maxMs)
        {
            var s = new Summary { Frames = n, Over = overCounts };
            if (n <= 0)
            {
                s.P50Ms = s.P95Ms = s.P99Ms = s.P999Ms = s.MaxMs = double.NaN;
                return s;
            }
            s.MaxMs = maxMs;
            s.P50Ms = Percentile(buckets, n, 0.50, maxMs);
            s.P95Ms = Percentile(buckets, n, 0.95, maxMs);
            s.P99Ms = Percentile(buckets, n, 0.99, maxMs);
            s.P999Ms = Percentile(buckets, n, 0.999, maxMs);
            return s;
        }
        internal static double Percentile(int[] buckets, long n, double fraction, float maxMs)
        {
            long rank = (long)Math.Ceiling(fraction * n);
            if (rank < 1)
                rank = 1;
            long seen = 0;
            for (int i = 0; i < buckets.Length; i++)
            {
                int c = buckets[i];
                if (c <= 0)
                    continue;
                if (seen + c >= rank)
                {
                    if (i == BucketCount - 1)
                        return maxMs;
                    float lower = LowerEdge(i);
                    float width = i < FineBuckets ? FineStepMs : CoarseStepMs;
                    double value = lower + width * (rank - seen) / (double)c;
                    return Math.Min(value, maxMs);
                }
                seen += c;
            }
            return maxMs;
        }
    }
}
