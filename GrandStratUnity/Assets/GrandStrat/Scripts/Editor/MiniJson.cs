using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GrandStrat.EditorTools
{
    /// <summary>
    /// A small JSON reader for import tools. Unity's JsonUtility can't read GeoJSON, whose coordinate
    /// arrays nest to a depth that depends on the geometry type.
    ///
    /// Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers double,
    /// and the rest string, bool or null.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));

            var parser = new Parser(json);
            object value = parser.ReadValue();
            parser.SkipWhitespace();
            if (!parser.AtEnd) throw parser.Error("Unexpected content after the end of the document");
            return value;
        }

        public static Dictionary<string, object> ParseObject(string json)
        {
            return Parse(json) as Dictionary<string, object>
                   ?? throw new FormatException("Expected the JSON document to be an object.");
        }

        struct Parser
        {
            readonly string json;
            int pos;

            public Parser(string json)
            {
                this.json = json;
                pos = 0;
            }

            public bool AtEnd => pos >= json.Length;

            public FormatException Error(string message)
            {
                return new FormatException($"{message} at character {pos}.");
            }

            public void SkipWhitespace()
            {
                while (pos < json.Length)
                {
                    char c = json[pos];
                    if (c == ' ' || c == '\n' || c == '\r' || c == '\t' || c == '\uFEFF') pos++;
                    else break;
                }
            }

            public object ReadValue()
            {
                SkipWhitespace();
                if (AtEnd) throw Error("Unexpected end of document");

                char c = json[pos];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': ReadLiteral("true"); return true;
                    case 'f': ReadLiteral("false"); return false;
                    case 'n': ReadLiteral("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error($"Unexpected character '{c}'");
                }
            }

            Dictionary<string, object> ReadObject()
            {
                var result = new Dictionary<string, object>();
                pos++; // {
                SkipWhitespace();
                if (!AtEnd && json[pos] == '}')
                {
                    pos++;
                    return result;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || json[pos] != '"') throw Error("Expected a property name");
                    string key = ReadString();
                    SkipWhitespace();
                    if (AtEnd || json[pos] != ':') throw Error("Expected ':'");
                    pos++;
                    result[key] = ReadValue();
                    SkipWhitespace();
                    if (AtEnd) throw Error("Unterminated object");
                    char c = json[pos++];
                    if (c == '}') return result;
                    if (c != ',') throw Error("Expected ',' or '}'");
                }
            }

            List<object> ReadArray()
            {
                var result = new List<object>();
                pos++; // [
                SkipWhitespace();
                if (!AtEnd && json[pos] == ']')
                {
                    pos++;
                    return result;
                }

                while (true)
                {
                    result.Add(ReadValue());
                    SkipWhitespace();
                    if (AtEnd) throw Error("Unterminated array");
                    char c = json[pos++];
                    if (c == ']') return result;
                    if (c != ',') throw Error("Expected ',' or ']'");
                }
            }

            string ReadString()
            {
                pos++; // opening quote
                int start = pos;

                // Fast path: no escapes.
                while (pos < json.Length)
                {
                    char c = json[pos];
                    if (c == '"')
                    {
                        string plain = json.Substring(start, pos - start);
                        pos++;
                        return plain;
                    }

                    if (c == '\\') break;
                    pos++;
                }

                var sb = new StringBuilder(json, start, pos - start, Math.Max(16, (pos - start) * 2));
                while (pos < json.Length)
                {
                    char c = json[pos++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }

                    if (pos >= json.Length) break;
                    char escape = json[pos++];
                    switch (escape)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > json.Length ||
                                !ushort.TryParse(json.AsSpan(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                            {
                                throw Error("Invalid \\u escape");
                            }

                            sb.Append((char)code);
                            pos += 4;
                            break;
                        default:
                            throw Error($"Invalid escape '\\{escape}'");
                    }
                }

                throw Error("Unterminated string");
            }

            double ReadNumber()
            {
                int start = pos;
                while (pos < json.Length)
                {
                    char c = json[pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') pos++;
                    else break;
                }

                if (!double.TryParse(json.AsSpan(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    pos = start;
                    throw Error("Invalid number");
                }

                return value;
            }

            void ReadLiteral(string literal)
            {
                if (string.CompareOrdinal(json, pos, literal, 0, literal.Length) != 0) throw Error($"Expected '{literal}'");
                pos += literal.Length;
            }
        }
    }
}
