namespace CSharpV.Cawd.Translation.Core.Test;

// A deterministic generator of sample values (SplitMix64), so that the tests that use random values give the same values at each run.
internal sealed class SampleGenerator(ulong seed)
{
    private ulong State = seed;

    // A value in [min, max).
    public long Next(long min, long max)
        => min + (long)(NextBits() % (ulong)(max - min));

    // A value in [0, 1).
    public double NextDouble()
        => (NextBits() >> 11) * (1.0 / (1UL << 53));

    private ulong NextBits()
    {
        State += 0x9E37_79B9_7F4A_7C15;

        ulong Bits = State;

        Bits = (Bits ^ (Bits >> 30)) * 0xBF58_476D_1CE4_E5B9;
        Bits = (Bits ^ (Bits >> 27)) * 0x94D0_49BB_1331_11EB;
        return Bits ^ (Bits >> 31);
    }
}
