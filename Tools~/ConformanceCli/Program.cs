// Runs the Golden Replay suite outside Unity, so the C# engine can be checked in
// CI without an Editor licence. Unity ignores folders ending in `~`, so nothing
// here is ever compiled into the package.
//
//   mcs -langversion:7.3 -out:conformance.exe -r:Newtonsoft.Json.dll \
//       Runtime/Core/*.cs Runtime/Conformance/*.cs Tools~/ConformanceCli/Program.cs
//   LIVAY_FIXTURES=../liv_ay_contract/fixtures mono conformance.exe

using System;
using Livay.Runtime;

internal static class Program
{
    private static int Main(string[] args)
    {
        var fixtures = args.Length > 0 ? args[0] : ConformanceRunner.FindFixtures(Environment.CurrentDirectory);
        if (string.IsNullOrEmpty(fixtures))
        {
            Console.Error.WriteLine("no fixtures: set LIVAY_FIXTURES or check out liv_ay_contract beside this repository");
            return 2;
        }

        var result = ConformanceRunner.Run(fixtures);
        Console.WriteLine("Golden Replay conformance — protocol " + result.ProtocolVersion);
        Console.WriteLine("  fixtures " + result.Fixtures + ", replays " + result.Replays + ", commands " + result.Commands);

        var exit = 0;
        if (result.Passed) Console.WriteLine("  no drift");
        else
        {
            Console.WriteLine("  DRIFT in " + result.Drift.Count + " fixture(s):");
            foreach (var drift in result.Drift) Console.WriteLine("    " + drift);
            exit = 1;
        }

        // The Loader's own gate, run over the same corpus: every shipped definition must
        // resolve every name it uses.
        var checkedDefs = 0;
        var faults = 0;
        foreach (var entry in ConformanceRunner.LoadManifest(fixtures).Fixtures)
        {
            var def = DefinitionLoader.Load(System.IO.File.ReadAllText(System.IO.Path.Combine(fixtures, entry.Definition)));
            checkedDefs++;
            foreach (var issue in DefinitionLoader.CheckReferences(def))
            {
                Console.WriteLine("    " + entry.Id + " " + issue);
                faults++;
            }
        }
        Console.WriteLine("Loader reference check — " + checkedDefs + " definitions, " + faults + " unresolved reference(s)");
        return faults > 0 ? 1 : exit;
    }
}
