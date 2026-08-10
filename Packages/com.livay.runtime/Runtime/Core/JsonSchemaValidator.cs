// JSON Schema validation for the Loader (B7) — the structural half of what the
// contract's ajv does.
//
// Not a general JSON Schema implementation: it supports exactly the keywords the
// Game Definition schema uses, and THROWS on any keyword it does not know rather
// than skipping it. That choice is the whole point. A validator that silently
// ignores an unrecognised keyword keeps reporting "valid" as the schema grows
// stricter, which is worse than having no validator — it would let the runtime
// accept definitions the contract rejects while claiming to agree with it.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime
{
    public class SchemaError
    {
        /// JSON Pointer into the instance, e.g. `/moves/0/rule`. Empty at the root.
        public string InstancePath;
        public string Message;

        public override string ToString()
        {
            return (InstancePath.Length == 0 ? "(root)" : InstancePath) + ": " + Message;
        }
    }

    public static class JsonSchemaValidator
    {
        private static readonly HashSet<string> Annotations = new HashSet<string>
        {
            "$schema", "$id", "title", "description", "$comment", "default", "examples"
        };

        /// Keywords with an implementation below. Anything else is a hard error.
        private static readonly HashSet<string> Supported = new HashSet<string>
        {
            "type", "properties", "required", "additionalProperties", "items",
            "enum", "const", "minimum", "minItems", "maxItems", "uniqueItems",
            "oneOf", "pattern", "minLength", "minProperties"
        };

        /// Walks the whole schema up front, so an unsupported keyword is caught even in
        /// a branch this particular instance never reaches.
        public static void AssertSupported(JObject schema, string at = "#")
        {
            foreach (var prop in schema.Properties())
            {
                var name = prop.Name;
                if (Annotations.Contains(name)) continue;
                if (!Supported.Contains(name))
                {
                    throw new EngineError("UNSUPPORTED_SCHEMA_KEYWORD",
                        at + ": this validator does not implement \"" + name + "\"");
                }
                if (name == "properties")
                {
                    foreach (var sub in ((JObject)prop.Value).Properties())
                    {
                        AssertSupported((JObject)sub.Value, at + "/properties/" + sub.Name);
                    }
                }
                else if (name == "additionalProperties" && prop.Value.Type == JTokenType.Object)
                {
                    AssertSupported((JObject)prop.Value, at + "/additionalProperties");
                }
                else if (name == "items" && prop.Value.Type == JTokenType.Object)
                {
                    AssertSupported((JObject)prop.Value, at + "/items");
                }
                else if (name == "oneOf")
                {
                    var branches = (JArray)prop.Value;
                    for (var i = 0; i < branches.Count; i++)
                    {
                        AssertSupported((JObject)branches[i], at + "/oneOf/" + i);
                    }
                }
            }
        }

        public static List<SchemaError> Validate(JToken instance, JObject schema)
        {
            AssertSupported(schema);
            var errors = new List<SchemaError>();
            Apply(instance, schema, "", errors);
            return errors;
        }

        private static void Fail(List<SchemaError> errors, string path, string message)
        {
            errors.Add(new SchemaError { InstancePath = path, Message = message });
        }

        private static void Apply(JToken inst, JObject schema, string path, List<SchemaError> errors)
        {
            JToken keyword;

            if (schema.TryGetValue("type", out keyword) && !TypeMatches(inst, keyword))
            {
                Fail(errors, path, "must be " + DescribeType(keyword));
                // A value of the wrong type cannot meaningfully be checked further; the
                // contract's ajv reports the same one fault and moves on.
                return;
            }

            if (schema.TryGetValue("const", out keyword) && !JToken.DeepEquals(inst, keyword))
            {
                Fail(errors, path, "must be equal to constant");
            }

            if (schema.TryGetValue("enum", out keyword))
            {
                var allowed = false;
                foreach (var option in (JArray)keyword) if (JToken.DeepEquals(inst, option)) allowed = true;
                if (!allowed) Fail(errors, path, "must be equal to one of the allowed values");
            }

            if (inst.Type == JTokenType.Integer || inst.Type == JTokenType.Float)
            {
                if (schema.TryGetValue("minimum", out keyword) && inst.Value<double>() < keyword.Value<double>())
                {
                    Fail(errors, path, "must be >= " + keyword.ToString(Newtonsoft.Json.Formatting.None));
                }
            }

            if (inst.Type == JTokenType.String)
            {
                if (schema.TryGetValue("minLength", out keyword) && inst.Value<string>().Length < keyword.Value<int>())
                {
                    Fail(errors, path, "must NOT have fewer than " + keyword.Value<int>() + " characters");
                }
                if (schema.TryGetValue("pattern", out keyword))
                {
                    var pattern = keyword.Value<string>();
                    // ECMAScript mode so `\d` and friends mean what they mean in the
                    // reference's JavaScript, not what .NET widens them to in Unicode.
                    if (!Regex.IsMatch(inst.Value<string>(), EndAnchored(pattern), RegexOptions.ECMAScript))
                    {
                        Fail(errors, path, "must match pattern \"" + pattern + "\"");
                    }
                }
            }

            if (inst.Type == JTokenType.Array)
            {
                var array = (JArray)inst;
                if (schema.TryGetValue("minItems", out keyword) && array.Count < keyword.Value<int>())
                {
                    Fail(errors, path, "must NOT have fewer than " + keyword.Value<int>() + " items");
                }
                if (schema.TryGetValue("maxItems", out keyword) && array.Count > keyword.Value<int>())
                {
                    Fail(errors, path, "must NOT have more than " + keyword.Value<int>() + " items");
                }
                if (schema.TryGetValue("uniqueItems", out keyword) && keyword.Value<bool>())
                {
                    for (var i = 1; i < array.Count; i++)
                    {
                        for (var j = 0; j < i; j++)
                        {
                            if (JToken.DeepEquals(array[i], array[j]))
                            {
                                // The later index is named first, as ajv names it.
                                Fail(errors, path,
                                    "must NOT have duplicate items (items ## " + i + " and " + j + " are identical)");
                                i = array.Count; // ajv reports the first duplicate only
                                break;
                            }
                        }
                    }
                }
                if (schema.TryGetValue("items", out keyword))
                {
                    for (var i = 0; i < array.Count; i++)
                    {
                        Apply(array[i], (JObject)keyword, path + "/" + i, errors);
                    }
                }
            }

            if (inst.Type == JTokenType.Object)
            {
                var obj = (JObject)inst;
                JToken properties;
                schema.TryGetValue("properties", out properties);

                if (schema.TryGetValue("additionalProperties", out keyword) &&
                    keyword.Type == JTokenType.Boolean && !keyword.Value<bool>())
                {
                    foreach (var prop in obj.Properties())
                    {
                        if (properties == null || ((JObject)properties).Property(prop.Name) == null)
                        {
                            Fail(errors, path, "must NOT have additional properties");
                        }
                    }
                }

                if (schema.TryGetValue("minProperties", out keyword) && obj.Count < keyword.Value<int>())
                {
                    Fail(errors, path, "must NOT have fewer than " + keyword.Value<int>() + " properties");
                }

                if (schema.TryGetValue("required", out keyword))
                {
                    foreach (var name in (JArray)keyword)
                    {
                        if (obj.Property(name.Value<string>()) == null)
                        {
                            Fail(errors, path, "must have required property '" + name.Value<string>() + "'");
                        }
                    }
                }

                if (properties != null)
                {
                    foreach (var declared in ((JObject)properties).Properties())
                    {
                        var actual = obj.Property(declared.Name);
                        if (actual == null) continue;
                        Apply(actual.Value, (JObject)declared.Value, path + "/" + Escape(declared.Name), errors);
                    }
                }

                if (schema.TryGetValue("additionalProperties", out keyword) && keyword.Type == JTokenType.Object)
                {
                    foreach (var prop in obj.Properties())
                    {
                        if (properties != null && ((JObject)properties).Property(prop.Name) != null) continue;
                        Apply(prop.Value, (JObject)keyword, path + "/" + Escape(prop.Name), errors);
                    }
                }
            }

            if (schema.TryGetValue("oneOf", out keyword))
            {
                var branches = (JArray)keyword;
                var matched = 0;
                var branchErrors = new List<SchemaError>();
                foreach (var branch in branches)
                {
                    var attempt = new List<SchemaError>();
                    Apply(inst, (JObject)branch, path, attempt);
                    if (attempt.Count == 0) matched++;
                    else branchErrors.AddRange(attempt);
                }
                if (matched != 1)
                {
                    errors.AddRange(branchErrors);
                    Fail(errors, path, "must match exactly one schema in oneOf");
                }
            }
        }

        /// Rewrite `$` as `\z`.
        ///
        /// In JavaScript without the `m` flag, `$` means the absolute end of the input.
        /// In .NET it also matches just BEFORE a trailing newline, and no RegexOptions
        /// turns that off — so `"1.0.0\n"` would satisfy `^1\.\d+\.\d+$` here while ajv
        /// rejects it, which is exactly the "the studio says no but the runtime says yes"
        /// split the dual implementation exists to prevent.
        ///
        /// Only a `$` that is unescaped and outside a character class is an anchor.
        internal static string EndAnchored(string pattern)
        {
            var rewritten = new System.Text.StringBuilder(pattern.Length + 4);
            var inClass = false;
            for (var i = 0; i < pattern.Length; i++)
            {
                var c = pattern[i];
                if (c == '\\' && i + 1 < pattern.Length)
                {
                    rewritten.Append(c).Append(pattern[i + 1]);
                    i++;
                    continue;
                }
                if (c == '[') inClass = true;
                else if (c == ']') inClass = false;
                else if (c == '$' && !inClass)
                {
                    rewritten.Append("\\z");
                    continue;
                }
                rewritten.Append(c);
            }
            return rewritten.ToString();
        }

        private static string Escape(string token)
        {
            return token.Replace("~", "~0").Replace("/", "~1");
        }

        private static bool TypeMatches(JToken inst, JToken type)
        {
            if (type.Type == JTokenType.Array)
            {
                foreach (var one in (JArray)type) if (IsType(inst, one.Value<string>())) return true;
                return false;
            }
            return IsType(inst, type.Value<string>());
        }

        private static bool IsType(JToken inst, string type)
        {
            switch (type)
            {
                case "object": return inst.Type == JTokenType.Object;
                case "array": return inst.Type == JTokenType.Array;
                case "string": return inst.Type == JTokenType.String;
                case "boolean": return inst.Type == JTokenType.Boolean;
                case "null": return inst.Type == JTokenType.Null;
                case "number": return inst.Type == JTokenType.Integer || inst.Type == JTokenType.Float;
                case "integer":
                    // JSON has one number type; `1.0` is an integer in JavaScript and so it
                    // is here, even though Newtonsoft parses it as a float.
                    if (inst.Type == JTokenType.Integer) return true;
                    if (inst.Type != JTokenType.Float) return false;
                    var value = inst.Value<double>();
                    return Math.Floor(value) == value && !double.IsInfinity(value);
                default: throw new EngineError("UNSUPPORTED_SCHEMA_TYPE", "unknown type \"" + type + "\"");
            }
        }

        private static string DescribeType(JToken type)
        {
            if (type.Type != JTokenType.Array) return type.Value<string>();
            var names = new List<string>();
            foreach (var one in (JArray)type) names.Add(one.Value<string>());
            return string.Join(",", names.ToArray());
        }
    }
}
