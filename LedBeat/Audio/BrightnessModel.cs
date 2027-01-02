namespace LedBeat.Audio;

/// <summary>
/// Shared brightness mapping used by real audio and the hardware-free simulation.
/// Duties are always clamped to the safe hardware limit (0x00..0xB8).
/// </summary>
public static class BrightnessModel
{
    public const int DefaultDutyLimit = 0xB8;

    public static int BlinkDuty(long nowMs, long beatStartMs, int idleDuty, int maxDuty, int fadeMs, int dutyLimit = DefaultDutyLimit)
    {
        dutyLimit = Math.Clamp(dutyLimit, 0, 255);
        maxDuty = Math.Clamp(maxDuty, 0, dutyLimit);
        idleDuty = Math.Clamp(idleDuty, 0, maxDuty);
        fadeMs = Math.Max(30, fadeMs);

        double env = 0.0;
        if (beatStartMs != long.MinValue)
        {
            double elapsed = nowMs - beatStartMs;
            env = Math.Clamp(1.0 - elapsed / fadeMs, 0.0, 1.0);
        }
        double shaped = env * env * (3.0 - 2.0 * env);
        return Math.Clamp((int)Math.Round(idleDuty + shaped * (maxDuty - idleDuty)), 0, dutyLimit);
    }

    public static int PulseDuty(ref double env, float level, double dtSeconds, int maxDuty, int dutyLimit = DefaultDutyLimit)
    {
        dutyLimit = Math.Clamp(dutyLimit, 0, 255);
        maxDuty = Math.Clamp(maxDuty, 0, dutyLimit);
        double target = Math.Pow(Math.Clamp(level, 0f, 1f), 1.4);
        dtSeconds = Math.Clamp(dtSeconds, 0.002, 0.1);
        double attack = 1.0 - Math.Exp(-dtSeconds / 0.012);
        double release = 1.0 - Math.Exp(-dtSeconds / 0.16);
        if (target > env) env += (target - env) * attack;
        else env += (target - env) * release;
        env = Math.Clamp(env, 0.0, 1.0);
        return Math.Clamp((int)Math.Round(env * maxDuty), 0, dutyLimit);
    }
}
