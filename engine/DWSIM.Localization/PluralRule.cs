//    The plural rule of a gettext catalog ("Plural-Forms: nplurals=2; plural=(n > 1);").
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Text.RegularExpressions;

namespace DWSIM.Localization
{
    /// <summary>
    /// Evaluates the C expression of a "Plural-Forms" header for a count n. The expression may use
    /// n, integers, parentheses, the ternary operator and the arithmetic, comparison and logical
    /// operators, which is everything the gettext rules of the common languages need.
    /// </summary>
    public class PluralRule
    {
        public int Count { get; private set; }

        private readonly string _expression;

        /// <summary>The English rule: one form for 1, another for the rest.</summary>
        public static readonly PluralRule English = new PluralRule(2, "n != 1");

        public PluralRule(int count, string expression)
        {
            Count = Math.Max(1, count);
            _expression = expression;
            Evaluate(1);   // fails here, when the catalog is read, if the expression is invalid
        }

        /// <summary>Reads the value of a "Plural-Forms" header; English when it is missing.</summary>
        public static PluralRule FromHeader(string header)
        {
            if (string.IsNullOrWhiteSpace(header)) return English;
            var count = Regex.Match(header, @"nplurals\s*=\s*(\d+)");
            var plural = Regex.Match(header, @"plural\s*=\s*([^;]+)");
            if (!count.Success || !plural.Success) return English;
            return new PluralRule(int.Parse(count.Groups[1].Value), plural.Groups[1].Value.Trim());
        }

        /// <summary>The index of the form to use for n, always within 0 and Count - 1.</summary>
        public int Evaluate(long n)
        {
            var parser = new Parser(_expression, n);
            var value = parser.ParseTernary();
            parser.ExpectEnd();
            if (value < 0 || value >= Count) return 0;
            return (int)value;
        }

        private class Parser
        {
            private readonly string _s;
            private readonly long _n;
            private int _p;

            public Parser(string s, long n)
            {
                _s = s;
                _n = n;
            }

            public void ExpectEnd()
            {
                Skip();
                if (_p < _s.Length) throw new FormatException("Unexpected '" + _s.Substring(_p) + "' in the plural rule '" + _s + "'.");
            }

            private void Skip()
            {
                while (_p < _s.Length && char.IsWhiteSpace(_s[_p])) _p++;
            }

            private bool Take(string op)
            {
                Skip();
                if (string.CompareOrdinal(_s, _p, op, 0, op.Length) != 0) return false;
                // "<" must not take the first character of "<=", nor "|" of "||"
                if (op.Length == 1 && _p + 1 < _s.Length)
                {
                    var next = _s[_p + 1];
                    if ((op == "<" || op == ">" || op == "!" || op == "=") && next == '=') return false;
                    if ((op == "&" && next == '&') || (op == "|" && next == '|')) return false;
                }
                _p += op.Length;
                return true;
            }

            public long ParseTernary()
            {
                var condition = ParseOr();
                if (!Take("?")) return condition;
                var yes = ParseTernary();
                if (!Take(":")) throw new FormatException("Missing ':' in the plural rule '" + _s + "'.");
                var no = ParseTernary();
                return condition != 0 ? yes : no;
            }

            private long ParseOr()
            {
                var left = ParseAnd();
                while (Take("||")) { var right = ParseAnd(); left = (left != 0 || right != 0) ? 1 : 0; }
                return left;
            }

            private long ParseAnd()
            {
                var left = ParseEquality();
                while (Take("&&")) { var right = ParseEquality(); left = (left != 0 && right != 0) ? 1 : 0; }
                return left;
            }

            private long ParseEquality()
            {
                var left = ParseRelational();
                while (true)
                {
                    if (Take("==")) left = left == ParseRelational() ? 1 : 0;
                    else if (Take("!=")) left = left != ParseRelational() ? 1 : 0;
                    else return left;
                }
            }

            private long ParseRelational()
            {
                var left = ParseAdditive();
                while (true)
                {
                    if (Take("<=")) left = left <= ParseAdditive() ? 1 : 0;
                    else if (Take(">=")) left = left >= ParseAdditive() ? 1 : 0;
                    else if (Take("<")) left = left < ParseAdditive() ? 1 : 0;
                    else if (Take(">")) left = left > ParseAdditive() ? 1 : 0;
                    else return left;
                }
            }

            private long ParseAdditive()
            {
                var left = ParseMultiplicative();
                while (true)
                {
                    if (Take("+")) left += ParseMultiplicative();
                    else if (Take("-")) left -= ParseMultiplicative();
                    else return left;
                }
            }

            private long ParseMultiplicative()
            {
                var left = ParseUnary();
                while (true)
                {
                    if (Take("*")) left *= ParseUnary();
                    else if (Take("/")) { var d = ParseUnary(); left = d == 0 ? 0 : left / d; }
                    else if (Take("%")) { var d = ParseUnary(); left = d == 0 ? 0 : left % d; }
                    else return left;
                }
            }

            private long ParseUnary()
            {
                if (Take("!")) return ParseUnary() == 0 ? 1 : 0;
                if (Take("-")) return -ParseUnary();
                return ParsePrimary();
            }

            private long ParsePrimary()
            {
                Skip();
                if (Take("("))
                {
                    var value = ParseTernary();
                    if (!Take(")")) throw new FormatException("Missing ')' in the plural rule '" + _s + "'.");
                    return value;
                }
                if (_p < _s.Length && _s[_p] == 'n')
                {
                    _p++;
                    return _n;
                }
                var start = _p;
                while (_p < _s.Length && char.IsDigit(_s[_p])) _p++;
                if (_p == start) throw new FormatException("Unexpected text in the plural rule '" + _s + "'.");
                return long.Parse(_s.Substring(start, _p - start));
            }
        }
    }
}
