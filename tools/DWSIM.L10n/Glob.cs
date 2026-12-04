//    File globs ("ui/**/*.cs") for the l10n tool.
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DWSIM.Tools.L10n
{
    /// <summary>
    /// Globs with "**" (any number of folders), "*" (any name within a folder) and "?". The paths
    /// use "/" and are relative to the root.
    /// </summary>
    public static class Glob
    {
        public static Regex ToRegex(string glob)
        {
            var sb = new StringBuilder("^");
            var g = glob.Replace('\\', '/');
            for (var i = 0; i < g.Length; i++)
            {
                var c = g[i];
                if (c == '*' && i + 1 < g.Length && g[i + 1] == '*')
                {
                    if (i + 2 < g.Length && g[i + 2] == '/')
                    {
                        sb.Append("(?:.*/)?");
                        i += 2;
                    }
                    else
                    {
                        sb.Append(".*");
                        i++;
                    }
                }
                else if (c == '*') sb.Append("[^/]*");
                else if (c == '?') sb.Append("[^/]");
                else sb.Append(Regex.Escape(c.ToString()));
            }
            sb.Append('$');
            return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>The files under the root that match a glob and none of the exclusions, sorted.</summary>
        public static List<string> Files(string root, IEnumerable<string> globs, IEnumerable<string> exclude)
        {
            var excluded = exclude.Select(ToRegex).ToList();
            var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var glob in globs)
            {
                var g = glob.Replace('\\', '/');
                var regex = ToRegex(g);
                // the folder before the first wildcard, so that the search doesn't walk the whole tree
                var parts = g.Split('/');
                var fixedParts = parts.TakeWhile(p => p.IndexOfAny(new[] { '*', '?' }) < 0).ToList();
                if (fixedParts.Count == parts.Length)
                {
                    var single = Path.Combine(root, g);
                    if (File.Exists(single)) result.Add(Relative(root, single));
                    continue;
                }
                var start = Path.Combine(new[] { root }.Concat(fixedParts).ToArray());
                if (!Directory.Exists(start)) continue;
                foreach (var file in Directory.EnumerateFiles(start, "*", SearchOption.AllDirectories))
                {
                    var rel = Relative(root, file);
                    if (regex.IsMatch(rel) && !excluded.Any(x => x.IsMatch(rel))) result.Add(rel);
                }
            }
            return result.ToList();
        }

        public static string Relative(string root, string path)
        {
            return Path.GetRelativePath(root, path).Replace('\\', '/');
        }
    }
}
