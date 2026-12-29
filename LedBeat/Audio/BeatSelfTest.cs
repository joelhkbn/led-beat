namespace LedBeat.Audio;

public static class BeatSelfTest
{
    public static int Run(Action<string> write)
    {
        int failures = 0;

        int beats120 = CountBeats(120.0, 8.0, 0.6, 0.0);
        bool pass120 = beats120 >= 13 && beats120 <= 18;
        write($"{(pass120 ? "PASS" : "FAIL")} 120 BPM: terdeteksi {beats120} beat (harapan 16, toleransi 13-18)");
        if (!pass120) failures++;

        int beats90 = CountBeats(90.0, 7.0, 0.6, 0.0);
        bool pass90 = beats90 >= 8 && beats90 <= 12;
        write($"{(pass90 ? "PASS" : "FAIL")} 90 BPM: terdeteksi {beats90} beat (harapan 10, toleransi 8-12)");
        if (!pass90) failures++;

        var silence = new BeatDetector(48000) { Sensitivity = 1.8, MinIntervalMs = 120 };
        int silentBeats = 0;
        var zeros = new float[4800];
        for (int i = 0; i < 300; i++) silentBeats += silence.Process(zeros, zeros.Length).Count;
        bool passSilence = silentBeats == 0;
        write($"{(passSilence ? "PASS" : "FAIL")} Hening 3 detik: terdeteksi {silentBeats} beat (harapan 0)");
        if (!passSilence) failures++;

        var tone = new BeatDetector(48000) { Sensitivity = 1.8, MinIntervalMs = 120 };
        int toneBeats = 0;
        const int sr = 48000;
        int total = sr * 3;
        var chunk = new float[480];
        for (int pos = 0; pos < total; pos += chunk.Length)
        {
            for (int i = 0; i < chunk.Length; i++)
            {
                double t = (pos + i) / (double)sr;
                chunk[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 70 * t));
            }
            toneBeats += tone.Process(chunk, chunk.Length).Count;
        }
        bool passTone = toneBeats <= 2;
        write($"{(passTone ? "PASS" : "FAIL")} Nada bass kontinu 3 detik: terdeteksi {toneBeats} beat (harapan <= 2)");
        if (!passTone) failures++;

        int beatsNoisy = CountBeats(110.0, 7.0, 0.45, 0.03);
        bool passNoisy = beatsNoisy >= 9 && beatsNoisy <= 15;
        write($"{(passNoisy ? "PASS" : "FAIL")} 110 BPM + noise: terdeteksi {beatsNoisy} beat (harapan 12-13, toleransi 9-15)");
        if (!passNoisy) failures++;

        write(failures == 0 ? "SELFTEST OK" : $"SELFTEST GAGAL ({failures} tes)");
        return failures == 0 ? 0 : 1;
    }

    private static int CountBeats(double bpm, double seconds, double amplitude, double noise)
    {
        const int sr = 48000;
        var detector = new BeatDetector(sr) { Sensitivity = 1.8, MinIntervalMs = 120 };
        double period = 60.0 / bpm;
        int totalSamples = (int)(sr * seconds);
        var samples = new float[totalSamples];
        var rng = new Random(1234);

        for (int i = 0; i < totalSamples; i++)
        {
            double t = i / (double)sr;
            double phase = t % period;
            double kick = 0;
            if (phase < 0.12)
            {
                double env = Math.Exp(-phase / 0.035);
                double freq = 55 + 60 * Math.Exp(-phase / 0.025);
                kick = amplitude * env * Math.Sin(2 * Math.PI * freq * phase);
            }
            double n = noise > 0 ? (rng.NextDouble() * 2 - 1) * noise : 0;
            samples[i] = (float)(kick + n);
        }

        int beats = 0;
        var chunk = new float[480];
        for (int pos = 0; pos + chunk.Length <= samples.Length; pos += chunk.Length)
        {
            Array.Copy(samples, pos, chunk, 0, chunk.Length);
            beats += detector.Process(chunk, chunk.Length).Count;
        }
        return beats;
    }
}
