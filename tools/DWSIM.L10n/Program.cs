//    The translation tool of DWSIM.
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

namespace DWSIM.Tools.L10n
{
    public static class Program
    {
        private const string Usage = @"DWSIM.L10n <command> [options]

Commands:
  extract   Reads the sources of each domain and writes locales/templates/<domain>.pot.
  merge     Brings locales/<language>/<domain>.po up to date with the templates. With
            --language, it creates the catalogs of a new language.
  check     Counts the translated, fuzzy and missing texts of each catalog, and reports the
            files that don't parse and the translations whose placeholders differ from the
            English text. With --verbose, it also lists the texts that don't follow the glossary.
  seed      Fills the empty entries of the catalogs from the translations of the old .resx
            files that --legacy lists, as fuzzy entries for a translator to review.

Options:
  --config <file>      The l10n.json file (default: locales/l10n.json).
  --domain <name>      Only this domain (may repeat).
  --language <code>    Only this language (may repeat).
  --require-complete   check: exit with 1 when a text is missing or fuzzy.
  --verbose            check: list the glossary warnings; extract: list the texts built at
                       run time, which the code should pass to L10n.T(""... {0}"", value).
  --legacy <file>      seed: the JSON file that lists the old .resx files of each language.
  --check              extract: write nothing, and exit with 1 when a template lacks a text of
                       the sources or keeps one they no longer have.

Exit codes: 0 when everything is fine, 1 when --require-complete finds a missing text or
--check finds an outdated template, 2 on errors.";

        public static int Main(string[] args)
        {
            // the translations carry accents, and the Windows console would print them as "?"
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            if (args.Length == 0 || args[0] == "-h" || args[0] == "--help")
            {
                Console.WriteLine(Usage);
                return args.Length == 0 ? 2 : 0;
            }

            var command = args[0];
            var configPath = Path.Combine("locales", "l10n.json");
            var domains = new List<string>();
            var languages = new List<string>();
            var requireComplete = false;
            var verbose = false;
            var checkOnly = false;
            string legacy = null;
            for (var i = 1; i < args.Length; i++)
            {
                string Value()
                {
                    if (i + 1 >= args.Length) throw new ArgumentException(args[i] + " needs a value.");
                    return args[++i];
                }
                switch (args[i])
                {
                    case "--config": configPath = Value(); break;
                    case "--domain": domains.Add(Value()); break;
                    case "--language": languages.Add(Value()); break;
                    case "--require-complete": requireComplete = true; break;
                    case "--verbose": verbose = true; break;
                    case "--check": checkOnly = true; break;
                    case "--legacy": legacy = Value(); break;
                    default:
                        Console.Error.WriteLine("Unknown option " + args[i] + ".\n\n" + Usage);
                        return 2;
                }
            }

            try
            {
                var config = Config.Load(configPath);
                switch (command)
                {
                    case "extract": return Commands.Extract(config, domains, Console.Out, verbose, checkOnly);
                    case "merge": return Commands.Merge(config, domains, languages, Console.Out);
                    case "check": return Commands.Check(config, domains, languages, requireComplete, verbose, Console.Out);
                    case "seed":
                        if (legacy == null) throw new ArgumentException("seed needs --legacy <file>.");
                        return Seeder.Seed(config, legacy, domains, languages, Console.Out);
                    default:
                        Console.Error.WriteLine("Unknown command " + command + ".\n\n" + Usage);
                        return 2;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is FormatException || ex is System.Text.Json.JsonException)
            {
                Console.Error.WriteLine("error: " + ex.Message);
                return 2;
            }
        }
    }
}
