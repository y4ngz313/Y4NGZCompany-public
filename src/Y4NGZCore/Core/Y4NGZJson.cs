using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Y4NGZCompany.Core
{
    /// <summary>
    /// #591 — the dependency-free JSON layer every local persistence store
    /// reads and writes through.
    ///
    /// Unity's <c>JsonUtility</c> is not usable for local data in a shipped
    /// profile. It only sees fields the runtime knows are serializable, and in
    /// BepInEx that knowledge comes from the FixPluginTypesSerialization
    /// preloader patcher. When that patcher fails to run (wrong load order,
    /// an incompatible version, a profile that simply does not ship it), every
    /// plugin-declared serializable field is silently dropped: saves write
    /// <c>{}</c> and shipped packs load zero records, with no exception and no
    /// log line. That was observed on a real Thunderstore profile.
    ///
    /// So nothing here touches Unity serialization, and nothing here uses
    /// reflection either — reflection would only move the guesswork, not remove
    /// it. Each store declares its own mapping: a few explicit
    /// <c>Set*</c> calls to write a record and a few explicit <c>Get*</c> calls
    /// to read one back. Verbose on purpose; immune to the failure above.
    ///
    /// The on-disk shape matches what <c>JsonUtility.ToJson(prettyPrint: true)</c>
    /// produced (four-space indent, Vector3 as <c>{"x":..,"y":..,"z":..}</c>,
    /// fields in declaration order), so profiles that already hold valid files
    /// keep loading unchanged.
    /// </summary>
    internal static class Y4NGZJson
    {
        internal const string Indent = "    ";

        /// <summary>Serializes a document to pretty-printed JSON text.</summary>
        internal static string Write(Y4NGZJsonObject root, bool prettyPrint = true)
        {
            if (root == null)
                return "{}";

            StringBuilder builder = new StringBuilder(1024);
            root.WriteTo(builder, prettyPrint, 0);
            return builder.ToString();
        }

        /// <summary>
        /// Parses JSON text into a document, or returns null when the text is
        /// not a JSON object. Deliberately tolerant: trailing commas, comments
        /// and unknown fields are skipped rather than thrown on, because these
        /// files are hand-edited by authors as often as they are machine
        /// written.
        /// </summary>
        internal static Y4NGZJsonObject Parse(string text)
        {
            return TryParse(text, out Y4NGZJsonObject root, out _) ? root : null;
        }

        internal static bool TryParse(string text, out Y4NGZJsonObject root, out string error)
        {
            root = null;
            error = null;

            if (string.IsNullOrEmpty(text))
            {
                error = "empty document";
                return false;
            }

            try
            {
                Y4NGZJsonReader reader = new Y4NGZJsonReader(text);
                Y4NGZJsonValue value = reader.ReadValue();
                reader.SkipTrivia();
                root = value as Y4NGZJsonObject;
                if (root == null)
                {
                    error = "document root is not a JSON object";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Round-trippable invariant-culture float text. NaN and infinities are
        /// not representable in JSON; they are written as 0 rather than
        /// producing a file no parser can read back.
        /// </summary>
        internal static string FormatFloat(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return "0";
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static string FormatInt(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        internal static void WriteEscapedString(StringBuilder builder, string value)
        {
            builder.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': builder.Append("\\\""); break;
                        case '\\': builder.Append("\\\\"); break;
                        case '\b': builder.Append("\\b"); break;
                        case '\f': builder.Append("\\f"); break;
                        case '\n': builder.Append("\\n"); break;
                        case '\r': builder.Append("\\r"); break;
                        case '\t': builder.Append("\\t"); break;
                        default:
                            if (c < ' ')
                                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            else
                                builder.Append(c);
                            break;
                    }
                }
            }

            builder.Append('"');
        }

        internal static void AppendIndent(StringBuilder builder, bool prettyPrint, int depth)
        {
            if (!prettyPrint)
                return;

            for (int i = 0; i < depth; i++)
                builder.Append(Indent);
        }
    }

    internal abstract class Y4NGZJsonValue
    {
        internal abstract void WriteTo(StringBuilder builder, bool prettyPrint, int depth);
    }

    internal sealed class Y4NGZJsonString : Y4NGZJsonValue
    {
        internal Y4NGZJsonString(string value)
        {
            Value = value ?? string.Empty;
        }

        internal string Value { get; }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            Y4NGZJson.WriteEscapedString(builder, Value);
        }
    }

    /// <summary>
    /// Numbers keep their literal text. Reading a file and writing it back
    /// therefore does not quietly re-round every coordinate in it.
    /// </summary>
    internal sealed class Y4NGZJsonNumber : Y4NGZJsonValue
    {
        internal Y4NGZJsonNumber(string raw)
        {
            Raw = string.IsNullOrWhiteSpace(raw) ? "0" : raw;
        }

        internal string Raw { get; }

        internal float AsFloat(float fallback)
        {
            return float.TryParse(
                Raw,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out float parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed)
                ? parsed
                : fallback;
        }

        internal int AsInt(int fallback)
        {
            if (int.TryParse(Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                return parsed;

            // "3.0" and "1e2" are legal JSON for a field a store reads as an int.
            if (double.TryParse(Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double asDouble) &&
                asDouble >= int.MinValue && asDouble <= int.MaxValue)
                return (int)asDouble;

            return fallback;
        }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            builder.Append(Raw);
        }
    }

    internal sealed class Y4NGZJsonBool : Y4NGZJsonValue
    {
        internal Y4NGZJsonBool(bool value)
        {
            Value = value;
        }

        internal bool Value { get; }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            builder.Append(Value ? "true" : "false");
        }
    }

    internal sealed class Y4NGZJsonNull : Y4NGZJsonValue
    {
        internal static readonly Y4NGZJsonNull Instance = new Y4NGZJsonNull();

        private Y4NGZJsonNull()
        {
        }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            builder.Append("null");
        }
    }

    internal sealed class Y4NGZJsonArray : Y4NGZJsonValue
    {
        internal List<Y4NGZJsonValue> Items { get; } = new List<Y4NGZJsonValue>();

        internal int Count => Items.Count;

        internal void Add(Y4NGZJsonValue value)
        {
            Items.Add(value ?? Y4NGZJsonNull.Instance);
        }

        internal void AddString(string value)
        {
            Items.Add(new Y4NGZJsonString(value));
        }

        /// <summary>Appends a fresh object and hands it back for population.</summary>
        internal Y4NGZJsonObject AddObject()
        {
            Y4NGZJsonObject child = new Y4NGZJsonObject();
            Items.Add(child);
            return child;
        }

        internal Y4NGZJsonObject GetObject(int index)
        {
            return index >= 0 && index < Items.Count ? Items[index] as Y4NGZJsonObject : null;
        }

        internal string GetString(int index, string fallback = "")
        {
            if (index < 0 || index >= Items.Count)
                return fallback;
            return Items[index] is Y4NGZJsonString text ? text.Value : fallback;
        }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            if (Items.Count == 0)
            {
                builder.Append("[]");
                return;
            }

            builder.Append('[');
            for (int i = 0; i < Items.Count; i++)
            {
                if (i > 0)
                    builder.Append(',');
                if (prettyPrint)
                {
                    builder.Append('\n');
                    Y4NGZJson.AppendIndent(builder, true, depth + 1);
                }

                Items[i].WriteTo(builder, prettyPrint, depth + 1);
            }

            if (prettyPrint)
            {
                builder.Append('\n');
                Y4NGZJson.AppendIndent(builder, true, depth);
            }

            builder.Append(']');
        }
    }

    /// <summary>
    /// An ordered key/value map. Insertion order is preserved so a store's
    /// mapping code decides field order on disk, which is what keeps the output
    /// diffable against the files JsonUtility used to produce.
    /// </summary>
    internal sealed class Y4NGZJsonObject : Y4NGZJsonValue
    {
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, Y4NGZJsonValue> _values =
            new Dictionary<string, Y4NGZJsonValue>(StringComparer.Ordinal);

        internal int Count => _keys.Count;

        internal IReadOnlyList<string> Keys => _keys;

        internal bool Has(string key)
        {
            return !string.IsNullOrEmpty(key) && _values.ContainsKey(key);
        }

        internal void Set(string key, Y4NGZJsonValue value)
        {
            if (string.IsNullOrEmpty(key))
                return;

            if (!_values.ContainsKey(key))
                _keys.Add(key);
            _values[key] = value ?? Y4NGZJsonNull.Instance;
        }

        internal void SetString(string key, string value)
        {
            // A null string is written as "", matching what JsonUtility emitted:
            // stores that round-trip through this must not see a field appear
            // and disappear depending on whether it was ever assigned.
            Set(key, new Y4NGZJsonString(value ?? string.Empty));
        }

        internal void SetFloat(string key, float value)
        {
            Set(key, new Y4NGZJsonNumber(Y4NGZJson.FormatFloat(value)));
        }

        internal void SetInt(string key, int value)
        {
            Set(key, new Y4NGZJsonNumber(Y4NGZJson.FormatInt(value)));
        }

        internal void SetBool(string key, bool value)
        {
            Set(key, new Y4NGZJsonBool(value));
        }

        internal void SetVector3(string key, Vector3 value)
        {
            Y4NGZJsonObject vector = new Y4NGZJsonObject();
            vector.SetFloat("x", value.x);
            vector.SetFloat("y", value.y);
            vector.SetFloat("z", value.z);
            Set(key, vector);
        }

        internal void SetStringList(string key, IReadOnlyList<string> values)
        {
            Y4NGZJsonArray array = new Y4NGZJsonArray();
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                    array.AddString(values[i]);
            }

            Set(key, array);
        }

        /// <summary>Adds a fresh child object under <paramref name="key"/> and hands it back.</summary>
        internal Y4NGZJsonObject SetObject(string key)
        {
            Y4NGZJsonObject child = new Y4NGZJsonObject();
            Set(key, child);
            return child;
        }

        /// <summary>Adds a fresh child array under <paramref name="key"/> and hands it back.</summary>
        internal Y4NGZJsonArray SetArray(string key)
        {
            Y4NGZJsonArray child = new Y4NGZJsonArray();
            Set(key, child);
            return child;
        }

        internal Y4NGZJsonValue GetValue(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;
            return _values.TryGetValue(key, out Y4NGZJsonValue value) ? value : null;
        }

        internal string GetString(string key, string fallback = "")
        {
            Y4NGZJsonValue value = GetValue(key);
            if (value is Y4NGZJsonString text)
                return text.Value;
            // A number or bool where a string was expected is still readable
            // intent; a missing field is not.
            if (value is Y4NGZJsonNumber number)
                return number.Raw;
            if (value is Y4NGZJsonBool flag)
                return flag.Value ? "true" : "false";
            return fallback;
        }

        internal float GetFloat(string key, float fallback = 0f)
        {
            Y4NGZJsonValue value = GetValue(key);
            if (value is Y4NGZJsonNumber number)
                return number.AsFloat(fallback);
            if (value is Y4NGZJsonString text &&
                float.TryParse(text.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                return parsed;
            return fallback;
        }

        internal int GetInt(string key, int fallback = 0)
        {
            Y4NGZJsonValue value = GetValue(key);
            if (value is Y4NGZJsonNumber number)
                return number.AsInt(fallback);
            if (value is Y4NGZJsonString text &&
                int.TryParse(text.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                return parsed;
            return fallback;
        }

        internal bool GetBool(string key, bool fallback = false)
        {
            Y4NGZJsonValue value = GetValue(key);
            if (value is Y4NGZJsonBool flag)
                return flag.Value;
            if (value is Y4NGZJsonNumber number)
                return number.AsInt(fallback ? 1 : 0) != 0;
            if (value is Y4NGZJsonString text && bool.TryParse(text.Value, out bool parsed))
                return parsed;
            return fallback;
        }

        internal Vector3 GetVector3(string key)
        {
            return GetVector3(key, Vector3.zero);
        }

        internal Vector3 GetVector3(string key, Vector3 fallback)
        {
            Y4NGZJsonObject vector = GetObject(key);
            if (vector == null)
                return fallback;

            return new Vector3(
                vector.GetFloat("x", fallback.x),
                vector.GetFloat("y", fallback.y),
                vector.GetFloat("z", fallback.z));
        }

        internal Y4NGZJsonObject GetObject(string key)
        {
            return GetValue(key) as Y4NGZJsonObject;
        }

        internal Y4NGZJsonArray GetArray(string key)
        {
            return GetValue(key) as Y4NGZJsonArray;
        }

        internal List<string> GetStringList(string key)
        {
            List<string> result = new List<string>();
            Y4NGZJsonArray array = GetArray(key);
            if (array == null)
                return result;

            for (int i = 0; i < array.Count; i++)
            {
                if (array.Items[i] is Y4NGZJsonString text)
                    result.Add(text.Value);
            }

            return result;
        }

        internal override void WriteTo(StringBuilder builder, bool prettyPrint, int depth)
        {
            if (_keys.Count == 0)
            {
                builder.Append("{}");
                return;
            }

            builder.Append('{');
            for (int i = 0; i < _keys.Count; i++)
            {
                if (i > 0)
                    builder.Append(',');
                if (prettyPrint)
                {
                    builder.Append('\n');
                    Y4NGZJson.AppendIndent(builder, true, depth + 1);
                }

                Y4NGZJson.WriteEscapedString(builder, _keys[i]);
                builder.Append(':');
                if (prettyPrint)
                    builder.Append(' ');
                _values[_keys[i]].WriteTo(builder, prettyPrint, depth + 1);
            }

            if (prettyPrint)
            {
                builder.Append('\n');
                Y4NGZJson.AppendIndent(builder, true, depth);
            }

            builder.Append('}');
        }
    }

    /// <summary>
    /// Hand-rolled tokenizer. Small enough to read in one sitting, which is the
    /// point: the whole reason this file exists is that the previous parser was
    /// a black box that could fail silently.
    /// </summary>
    internal sealed class Y4NGZJsonReader
    {
        private const int MaxDepth = 64;

        private readonly string _text;
        private int _index;
        private int _depth;

        internal Y4NGZJsonReader(string text)
        {
            _text = text ?? string.Empty;
            _index = 0;

            // Strip a UTF-8 BOM the file reader may have left in place.
            if (_text.Length > 0 && _text[0] == '\uFEFF')
                _index = 1;
        }

        internal Y4NGZJsonValue ReadValue()
        {
            SkipTrivia();
            if (_index >= _text.Length)
                throw new FormatException("unexpected end of document");

            char c = _text[_index];
            switch (c)
            {
                case '{': return ReadObject();
                case '[': return ReadArray();
                case '"': return new Y4NGZJsonString(ReadString());
                case 't': ExpectLiteral("true"); return new Y4NGZJsonBool(true);
                case 'f': ExpectLiteral("false"); return new Y4NGZJsonBool(false);
                case 'n': ExpectLiteral("null"); return Y4NGZJsonNull.Instance;
                default: return ReadNumber();
            }
        }

        private Y4NGZJsonObject ReadObject()
        {
            EnterDepth();
            Y4NGZJsonObject result = new Y4NGZJsonObject();
            _index++; // '{'

            while (true)
            {
                SkipTrivia();
                if (_index >= _text.Length)
                    throw new FormatException("unterminated object");

                char c = _text[_index];
                if (c == '}')
                {
                    _index++;
                    _depth--;
                    return result;
                }

                if (c == ',')
                {
                    // Tolerated: leading and trailing commas from hand edits.
                    _index++;
                    continue;
                }

                if (c != '"')
                    throw new FormatException($"expected a property name at offset {_index}");

                string key = ReadString();
                SkipTrivia();
                if (_index >= _text.Length || _text[_index] != ':')
                    throw new FormatException($"expected ':' after property '{key}'");
                _index++;

                Y4NGZJsonValue value = ReadValue();
                result.Set(key, value);
            }
        }

        private Y4NGZJsonArray ReadArray()
        {
            EnterDepth();
            Y4NGZJsonArray result = new Y4NGZJsonArray();
            _index++; // '['

            while (true)
            {
                SkipTrivia();
                if (_index >= _text.Length)
                    throw new FormatException("unterminated array");

                char c = _text[_index];
                if (c == ']')
                {
                    _index++;
                    _depth--;
                    return result;
                }

                if (c == ',')
                {
                    _index++;
                    continue;
                }

                result.Add(ReadValue());
            }
        }

        private string ReadString()
        {
            _index++; // opening quote
            StringBuilder builder = new StringBuilder();

            while (_index < _text.Length)
            {
                char c = _text[_index++];
                if (c == '"')
                    return builder.ToString();

                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                if (_index >= _text.Length)
                    break;

                char escape = _text[_index++];
                switch (escape)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (_index + 4 > _text.Length)
                            throw new FormatException("truncated \\u escape");
                        builder.Append((char)ushort.Parse(
                            _text.Substring(_index, 4),
                            NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture));
                        _index += 4;
                        break;
                    default:
                        // Unknown escape: keep the character rather than losing it.
                        builder.Append(escape);
                        break;
                }
            }

            throw new FormatException("unterminated string");
        }

        private Y4NGZJsonNumber ReadNumber()
        {
            int start = _index;
            while (_index < _text.Length)
            {
                char c = _text[_index];
                bool isNumberChar = (c >= '0' && c <= '9') ||
                                    c == '-' || c == '+' || c == '.' ||
                                    c == 'e' || c == 'E';
                if (!isNumberChar)
                    break;
                _index++;
            }

            if (_index == start)
                throw new FormatException($"unexpected character '{_text[_index]}' at offset {_index}");

            return new Y4NGZJsonNumber(_text.Substring(start, _index - start));
        }

        private void ExpectLiteral(string literal)
        {
            if (_index + literal.Length > _text.Length ||
                string.CompareOrdinal(_text, _index, literal, 0, literal.Length) != 0)
                throw new FormatException($"expected '{literal}' at offset {_index}");
            _index += literal.Length;
        }

        internal void SkipTrivia()
        {
            while (_index < _text.Length)
            {
                char c = _text[_index];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF')
                {
                    _index++;
                    continue;
                }

                // JSON has no comments, but authored packs pick them up anyway.
                if (c == '/' && _index + 1 < _text.Length)
                {
                    char next = _text[_index + 1];
                    if (next == '/')
                    {
                        _index += 2;
                        while (_index < _text.Length && _text[_index] != '\n')
                            _index++;
                        continue;
                    }

                    if (next == '*')
                    {
                        _index += 2;
                        while (_index + 1 < _text.Length && !(_text[_index] == '*' && _text[_index + 1] == '/'))
                            _index++;
                        _index = Math.Min(_index + 2, _text.Length);
                        continue;
                    }
                }

                return;
            }
        }

        private void EnterDepth()
        {
            _depth++;
            if (_depth > MaxDepth)
                throw new FormatException("document nesting is too deep");
        }
    }
}
