using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DownloadMonitor.Core
{
    public sealed class VdfNode
    {
        public VdfNode(string name)
        {
            Name = name;
            Children = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
        }

        public string Name { get; }
        public string? Value { get; set; }
        public Dictionary<string, VdfNode> Children { get; }

        public string? GetString(string key)
        {
            return Children.TryGetValue(key, out var child) ? child.Value : null;
        }

        public long? GetInt64(string key)
        {
            var text = GetString(key);
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }

            return null;
        }

        public VdfNode? GetChild(string key)
        {
            return Children.TryGetValue(key, out var child) ? child : null;
        }
    }

    public static class VdfParser
    {
        public static VdfNode Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var parser = new Parser(text);
            var root = new VdfNode("root");
            parser.ParseInto(root);
            return root;
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _index;

            public Parser(string text)
            {
                _text = text;
            }

            public void ParseInto(VdfNode parent)
            {
                while (true)
                {
                    SkipTrivia();
                    if (_index >= _text.Length)
                    {
                        return;
                    }

                    if (_text[_index] == '}')
                    {
                        _index++;
                        return;
                    }

                    var key = ReadToken();
                    if (key == null)
                    {
                        return;
                    }

                    SkipTrivia();
                    var node = new VdfNode(key);
                    if (_index < _text.Length && _text[_index] == '{')
                    {
                        _index++;
                        ParseInto(node);
                    }
                    else
                    {
                        node.Value = ReadToken() ?? string.Empty;
                    }

                    parent.Children[key] = node;
                }
            }

            private string? ReadToken()
            {
                SkipTrivia();
                if (_index >= _text.Length)
                {
                    return null;
                }

                if (_text[_index] == '"')
                {
                    _index++;
                    var builder = new StringBuilder();
                    while (_index < _text.Length)
                    {
                        var c = _text[_index++];
                        if (c == '"')
                        {
                            break;
                        }

                        if (c == '\\' && _index < _text.Length)
                        {
                            var next = _text[_index++];
                            builder.Append(next == 'n' ? '\n' : next);
                        }
                        else
                        {
                            builder.Append(c);
                        }
                    }

                    return builder.ToString();
                }

                var start = _index;
                while (_index < _text.Length && !char.IsWhiteSpace(_text[_index]) && _text[_index] != '{' && _text[_index] != '}')
                {
                    _index++;
                }

                return _index > start ? _text.Substring(start, _index - start) : null;
            }

            private void SkipTrivia()
            {
                while (_index < _text.Length)
                {
                    var c = _text[_index];
                    if (char.IsWhiteSpace(c))
                    {
                        _index++;
                        continue;
                    }

                    if (c == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                    {
                        _index += 2;
                        while (_index < _text.Length && _text[_index] != '\n')
                        {
                            _index++;
                        }

                        continue;
                    }

                    break;
                }
            }
        }
    }
}
