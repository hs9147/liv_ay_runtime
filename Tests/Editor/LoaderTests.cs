// Loader gate tests (B7 / §3.2).
//
// The vendored schema is the one thing in this package copied from the contract, so
// the drift check below is what keeps that copy honest. Everything else here guards
// the validator's own failure modes — chiefly that it must never quietly approve a
// definition it did not fully understand.

using System.IO;
using System.Linq;
using Livay.Runtime;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Livay.Runtime.Tests
{
    public class LoaderTests
    {
        private static string ContractRoot()
        {
            var fixtures = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            if (fixtures == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES to run this");
            return Directory.GetParent(fixtures).FullName;
        }

        [Test]
        public void TheVendoredSchemaMatchesTheContractItIsStampedFrom()
        {
            var root = ContractRoot();
            var contractSchema = File.ReadAllText(Path.Combine(root, "schema", "game-definition.schema.json"));
            Assert.That(GameDefinitionSchema.Json, Is.EqualTo(contractSchema),
                "re-vendor with Tools~/sync-schema.py");
            var contractVersion = (string)JObject.Parse(File.ReadAllText(Path.Combine(root, "package.json")))["version"];
            Assert.That(GameDefinitionSchema.ContractVersion, Is.EqualTo(contractVersion));
        }

        [Test]
        public void TheValidatorRefusesASchemaKeywordItDoesNotImplement()
        {
            // The property that makes this validator trustworthy: as the contract's schema
            // grows stricter, an unimplemented keyword stops the Loader instead of being
            // skipped into a false "valid".
            var schema = JObject.Parse("{\"type\":\"object\",\"maxProperties\":1}");
            var error = Assert.Throws<EngineError>(() => JsonSchemaValidator.Validate(new JObject(), schema));
            Assert.That(error.Code, Is.EqualTo("UNSUPPORTED_SCHEMA_KEYWORD"));
            Assert.That(error.Message, Does.Contain("maxProperties"));
        }

        [Test]
        public void AnUnknownKeywordIsCaughtEvenInABranchTheInstanceNeverReaches()
        {
            var schema = JObject.Parse(
                "{\"type\":\"object\",\"properties\":{\"absent\":{\"type\":\"string\",\"format\":\"email\"}}}");
            Assert.Throws<EngineError>(() => JsonSchemaValidator.Validate(new JObject(), schema));
        }

        [Test]
        public void EveryShippedDefinitionPassesBothHalvesOfTheGate()
        {
            var root = ContractRoot();
            var fixtures = Path.Combine(root, "fixtures");
            var faults = new System.Collections.Generic.List<string>();
            var count = 0;
            foreach (var entry in ConformanceRunner.LoadManifest(fixtures).Fixtures)
            {
                var result = DefinitionLoader.Validate(File.ReadAllText(Path.Combine(fixtures, entry.Definition)));
                count++;
                faults.AddRange(result.Describe().Select(line => entry.Id + " " + line));
            }
            Assert.That(faults, Is.Empty);
            Assert.That(count, Is.GreaterThan(0));
        }

        [Test]
        public void AMalformedDefinitionIsRefusedWithAnAddressedLine()
        {
            var json = "{\"schemaVersion\":\"9.9.9\",\"id\":\"\",\"metadata\":{\"name\":{}},"
                       + "\"players\":[\"A\",\"A\"],\"turn\":{\"order\":[\"A\"],\"mode\":\"sequential\"},"
                       + "\"moves\":[],\"winConditions\":[]}";
            var result = DefinitionLoader.Validate(json);
            Assert.That(result.Valid, Is.False);
            var lines = result.Describe();
            Assert.That(lines, Has.Some.EqualTo("/schemaVersion: must match pattern \"^1\\.\\d+\\.\\d+$\""));
            Assert.That(lines, Has.Some.EqualTo("/id: must NOT have fewer than 1 characters"));
            Assert.That(lines, Has.Some.EqualTo("/metadata/name: must NOT have fewer than 1 properties"));
            Assert.That(lines, Has.Some.EqualTo(
                "/players: must NOT have duplicate items (items ## 1 and 0 are identical)"));
            Assert.Throws<EngineError>(() => DefinitionLoader.Assert(json));
        }

        [Test]
        public void ReferencesAreNotCheckedOverAMalformedDefinition()
        {
            // Reporting the same fault twice in two vocabularies helps nobody, and the
            // reference check assumes a schema-shaped document to walk.
            var result = DefinitionLoader.Validate("{\"id\":\"x\"}");
            Assert.That(result.SchemaErrors, Is.Not.Empty);
            Assert.That(result.References, Is.Empty);
        }
    }
}
