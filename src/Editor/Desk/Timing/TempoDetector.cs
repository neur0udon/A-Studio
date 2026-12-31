using System.Runtime.InteropServices;

namespace AStudio;

// Estimate a single, constant grid in the same PCM time base as DeskAudio.
// All time coordinates below are milliseconds from the first decoded frame.
internal static class TempoDetector
{
    internal readonly record struct Estimate(double Bpm, int OffsetMs);
    readonly record struct Attack(int Time, double Weight);
    readonly record struct Grid(double Bpm, double Phase, double Strength);

    const int MaxSeconds = 360;
    const int MaxLag = 6000;

    internal static Estimate? Detect(DeskAudio.Clip clip, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        clip.Validate();
        if (clip.Seconds < 2) return null;
        var attacks = Attacks(clip, token);
        if (attacks.Length < 6 || attacks[^1].Time - attacks[0].Time < 1500) return null;
        var grid = Fit(attacks, token);
        if (grid == null) return null;

        double beat = 60000 / grid.Value.Bpm;
        double phase = grid.Value.Phase;
        // A grid is periodic. Keep the origin closest to audio zero so that a
        // long intro without drums is not lost. Chart time = music time + offset.
        if (phase > beat / 2) phase -= beat;
        return new(grid.Value.Bpm, -(int)Math.Round(phase));
    }

    // Two one-pole splits per channel. Sum band powers, not stereo samples:
    // a wide or opposite-phase transient must still register. Integrated energy
    // lets us compare short attack windows without resampling or copying PCM.
    struct Filters
    {
        double low, mid;
        internal void Add(double x, double a, double b, ref double bass, ref double body, ref double hi)
        {
            low += a * (x - low);
            mid += b * (x - mid);
            bass += low * low;
            body += (mid - low) * (mid - low);
            hi += (x - mid) * (x - mid);
        }
    }

    static Attack[] Attacks(DeskAudio.Clip clip, CancellationToken token)
    {
        int hz = clip.Hz, channels = clip.Channels;
        int frames = Math.Min(clip.Frames, hz * MaxSeconds);
        int length = (int)((long)frames * 1000 / hz);
        double[] bass = new double[length + 1], body = new double[length + 1], hi = new double[length + 1];
        double a = 1 - Math.Exp(-Math.Tau * 155 / hz), b = 1 - Math.Exp(-Math.Tau * 1650 / hz);
        Filters left = default, right = default;
        double lowEnergy = 0, midEnergy = 0, highEnergy = 0;
        int elapsed = 0, ms = 0;
        foreach (var part in clip.Segments(0))
        {
            var pcm = MemoryMarshal.Cast<byte,short>(part.Block.AsSpan(part.Offset, part.Count));
            for (int i = 0; i < pcm.Length && ms < length; i += channels)
            {
                if ((i & 32767) == 0) token.ThrowIfCancellationRequested();
                left.Add(pcm[i], a, b, ref lowEnergy, ref midEnergy, ref highEnergy);
                if (channels == 2) right.Add(pcm[i+1], a, b, ref lowEnergy, ref midEnergy, ref highEnergy);
                elapsed += 1000;
                if (elapsed < hz) continue;
                elapsed -= hz;
                ++ms;
                bass[ms] = lowEnergy;
                body[ms] = midEnergy;
                hi[ms] = highEnergy;
            }
            if (ms == length) break;
        }

        var flux = new double[length];
        void Band(double[] power, double weight)
        {
            double floor = Math.Max(6 * Math.Sqrt(hz * channels / 1000d), Math.Sqrt(power[length] / length) * .08);
            for (int i = 0; i < length - 5; ++i)
            {
                if ((i & 8191) == 0) token.ThrowIfCancellationRequested();
                double before = Math.Sqrt((power[i] - power[Math.Max(0, i-14)]) / 14);
                double after = Math.Sqrt((power[i+5] - power[i]) / 5);
                if (after <= before * 1.12) continue;
                int first = Math.Max(0,i-350), last = Math.Min(length,i+350);
                double local = Math.Sqrt((power[last] - power[first]) / (last-first));
                flux[i] += weight * (after - before * 1.12) / (floor + .95 * local + .06 * after);
            }
        }
        Band(bass, 1.15); Band(body, 1); Band(hi, .85);
        // Keep one attack per short burst. Distractors in a dense hi-hat
        // pattern should not drown out a clear but quieter section elsewhere.
        var onsets = new List<Attack>();
        double gate = Math.Max(.18, flux.Average() * 1.6);
        for (int i = 0; i < length; ++i)
        {
            if (flux[i] < gate || (i > 0 && flux[i-1] > flux[i]) || (i+1 < length && flux[i+1] >= flux[i])) continue;
            var point = new Attack(i, flux[i] - gate * .65);
            if (onsets.Count == 0 || i - onsets[^1].Time >= 40) onsets.Add(point);
            else if (point.Weight > onsets[^1].Weight) onsets[^1] = point;
        }
        return onsets.ToArray();
    }

    // A weighted interval histogram finds candidate tempos locally, even
    // through rests. A second pass then tests phase agreement across the song.
    static Grid? Fit(Attack[] hits, CancellationToken token)
    {
        var lags = new double[MaxLag+1];
        for (int i = 0; i < hits.Length; ++i)
        {
            if ((i & 127) == 0) token.ThrowIfCancellationRequested();
            for (int j = i+1; j < hits.Length; ++j)
            {
                int lag = hits[j].Time - hits[i].Time;
                if (lag > MaxLag) break;
                lags[lag] += hits[i].Weight * hits[j].Weight;
            }
        }
        var strong = new double[lags.Length];
        for (int i = 100; i < MaxLag-40; ++i)
        {
            double peak = 0, nearby = 0;
            for (int k = -35; k <= 35; ++k)
            {
                nearby += lags[i+k];
                if (Math.Abs(k) < 14) peak += lags[i+k] * (14 - Math.Abs(k)) / 14;
            }
            strong[i] = Math.Max(0, peak - nearby * (14d / 71));
        }
        double Periodicity(double rate)
        {
            double period = 60000 / rate;
            double Lag(int k)
            {
                int index = (int)Math.Round(k * period);
                return index < strong.Length ? strong[index] : 0;
            }
            return Lag(1) + .75*Lag(2) + .5*Lag(3) + .45*Lag(4) + .3*Lag(6) + .2*Lag(8);
        }
        var seeds = new List<double>();
        for (int tenth = 480; tenth <= 3000; ++tenth) seeds.Add(tenth / 10d);
        var candidates = new List<double>();
        foreach (double bpm in seeds.OrderByDescending(Periodicity))
        {
            if (candidates.All(x => Math.Abs(x - bpm) > .018 * bpm)) candidates.Add(bpm);
            if (candidates.Count == 10) break;
        }

        double total = hits.Sum(x => x.Weight);
        double variance = hits.Sum(x => x.Weight * x.Weight);
        int duration = hits[^1].Time - hits[0].Time;
        var folded = new double[640]; // two-ms bins, wrapping continuously at the beat
        Grid Fold(double bpm)
        {
            token.ThrowIfCancellationRequested();
            double period = 60000 / bpm;
            int n = (int)Math.Round(period / 2);
            Array.Clear(folded, 0, n);
            foreach (var hit in hits)
            {
                double x = hit.Time / period;
                double bin = (x - Math.Floor(x)) * n;
                int index = (int)bin;
                double fraction = bin - index;
                folded[index % n] += hit.Weight * (1 - fraction);
                folded[(index+1) % n] += hit.Weight * fraction;
            }
            double best = 0;
            int mode = 0;
            const int radius = 8;
            for (int i = 0; i < n; ++i)
            {
                double value = folded[i] * radius;
                for (int k = 1; k < radius; ++k)
                    value += (radius-k) * (folded[(i+n-k)%n] + folded[(i+k)%n]);
                if (value > best) { mode = i; best = value; }
            }
            double fractionOfBeat = radius / (double)n;
            double excess = best / radius - total * fractionOfBeat;
            return new(bpm, mode * period / n, excess / total);
        }

        Grid best = default;
        double bestScore = 0, peakScore = Periodicity(candidates[0]);
        if (peakScore <= 0) return null;
        foreach (double bpm in candidates)
        {
            double step = Math.Clamp(bpm * 9 / duration, .01, .15);
            double span = Math.Max(.45, bpm * .005);
            var g = Fold(bpm);
            int steps = (int)(span / step);
            for (int i = -steps; i <= steps; ++i)
            {
                double trial = bpm + i*step;
                if (i == 0 || trial is < 48 or > 300) continue;
                var check = Fold(trial);
                if (check.Strength > g.Strength) g = check;
            }
            double support = Periodicity(g.Bpm) / peakScore;
            // Dividing the period can place every hit on a grid with empty
            // intervening beats. Prefer a grid with stronger support per beat.
            double score = g.Strength * Math.Pow(120 / g.Bpm, .64) * (.35 + .65 * support);
            if (score > bestScore) { bestScore = score; best = g; }
        }
        if (bestScore == 0) return null;

        double beat = 60000 / best.Bpm;
        double random = Math.Sqrt(variance * (16 / beat) * (2d / 3));
        if (best.Strength < .072 || best.Strength * total < 5 * random) return null;
        // Fit the residual drift of attacks near the winning grid. A fixed
        // drift budget avoids rounding e.g. 128.375 to 128 on a long song.
        double phase = best.Phase;
        for (int pass = 0; pass < 2; ++pass)
        {
            double weight = 0, time = 0, sum = 0, cross = 0, square = 0;
            int count = 0;
            foreach (var hit in hits)
            {
                double index = Math.Round((hit.Time - phase) / beat);
                double error = hit.Time - phase - index * beat;
                if (Math.Abs(error) > 14) continue;
                double w = hit.Weight / (1 + error * error / 64);
                weight += w;
                time += w * index;
                sum += w * error;
                cross += w * index * error;
                square += w * index * index;
                ++count;
            }
            if (count < 6 || weight == 0) return null;
            double spread = square - time*time/weight;
            if (spread <= 0) return null;
            double slope = (cross - sum*time/weight) / spread;
            double rate = Math.Clamp(60000 / (beat + slope), 48, 300);
            for (int digits = 0; digits <= 3; ++digits)
            {
                double simple = Math.Round(rate, digits);
                if (digits < 3 && Math.Abs(simple-rate) * duration / rate > (digits == 0 ? 4 : 1)) continue;
                rate = simple;
                break;
            }
            double period = 60000 / rate;
            phase += (sum - (period-beat) * time) / weight;
            beat = period;
            best = new Grid(rate, (phase % beat + beat) % beat, best.Strength);
        }
        return best;
    }
}
