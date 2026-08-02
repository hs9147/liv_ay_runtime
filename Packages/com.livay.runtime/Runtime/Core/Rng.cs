// Deterministic PRNG (B4) — port of the reference's mulberry32.
//
// Every random draw in the system comes from here: dice, shuffles, dealt setups.
// Physics never decides anything (U1). The die is rolled by this generator first
// and the presentation layer then lands the model showing that face, because a
// physics result varies with device, frame rate and engine version — and the
// moment such a value enters the state, replay and network sync are gone.

namespace Livay.Runtime
{
    public static class Rng
    {
        /// One step of mulberry32. All arithmetic is unsigned 32-bit and wraps, which
        /// is what JavaScript's `Math.imul` + `>>> 0` do in the reference.
        public static uint Next(uint s)
        {
            unchecked
            {
                var t = s + 0x6d2b79f5u;
                t = (t ^ (t >> 15)) * (t | 1u);
                t = t ^ (t + (t ^ (t >> 7)) * (t | 61u));
                return t ^ (t >> 14);
            }
        }

        /// Seeded Fisher–Yates. Returns the shuffled copy; `seed` is advanced in place.
        public static System.Collections.Generic.List<T> Shuffle<T>(
            System.Collections.Generic.IList<T> source, ref uint seed)
        {
            var a = new System.Collections.Generic.List<T>(source ?? (System.Collections.Generic.IList<T>)new T[0]);
            for (var i = a.Count - 1; i > 0; i--)
            {
                seed = Next(seed);
                var j = (int)(seed % (uint)(i + 1));
                var tmp = a[i];
                a[i] = a[j];
                a[j] = tmp;
            }
            return a;
        }
    }
}
