/*
 * This file is part of Minotaur.
 *
 * Minotaur is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * Minotaur is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Affero General Public License for more details.
 *
 * You should have received a copy of the GNU Affero General Public License
 * along with Minotaur. If not, see <https://www.gnu.org/licenses/>.
 */

using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Minotaur.TextMateBridge;

/// <summary>
/// Minimal XML plist parser (legacy .tmLanguage files) producing plain
/// Dictionary/List/string/bool/long/double objects. BCL only, no dependencies.
/// The DOCTYPE declaration real plists carry is ignored (DtdProcessing.Ignore).
/// </summary>
public static class PlistXml
{
    public static object? Parse(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true };
        using var stringReader = new StringReader(xml);
        using var reader = XmlReader.Create(stringReader, settings);
        var doc = XDocument.Load(reader);
        var plist = doc.Root;
        if (plist == null || plist.Name.LocalName != "plist")
        {
            throw new InvalidDataException("Not an XML plist document");
        }

        return ParseValue(plist.Elements().FirstOrDefault());
    }

    private static object? ParseValue(XElement? element)
    {
        if (element == null)
        {
            return null;
        }

        switch (element.Name.LocalName)
        {
            case "dict":
                var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
                var children = element.Elements().ToList();
                for (var i = 0; i + 1 < children.Count; i += 2)
                {
                    if (children[i].Name.LocalName == "key")
                    {
                        dict[children[i].Value] = ParseValue(children[i + 1]);
                    }
                }

                return dict;
            case "array":
                return element.Elements().Select(ParseValue).ToList();
            case "string":
            case "data":
            case "date":
                return element.Value;
            case "integer":
                return long.Parse(element.Value, CultureInfo.InvariantCulture);
            case "real":
                return double.Parse(element.Value, CultureInfo.InvariantCulture);
            case "true":
                return true;
            case "false":
                return false;
            default:
                return null;
        }
    }
}
