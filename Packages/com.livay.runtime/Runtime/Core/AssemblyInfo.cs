// The test assembly is a separate assembly in Unity, so `internal` is invisible to
// it without this. Two helpers exist only so their rules can be pinned by name —
// the ECMAScript array-index test and the pattern end-anchor rewrite — and making
// them public to reach the tests would put them in the package's supported surface
// for every consumer.

using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Livay.Runtime.Tests")]
