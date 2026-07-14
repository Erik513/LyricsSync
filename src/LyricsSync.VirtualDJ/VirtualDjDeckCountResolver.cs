using System;
using System.IO;
using System.Xml;

namespace LyricsSync.VirtualDJ
{
    internal sealed class VirtualDjDeckCountResolver
    {
        public int Resolve(string virtualDjRoot)
        {
            var fromSettings = ResolveFromSettings(virtualDjRoot);
            return fromSettings > 0 ? fromSettings : 2;
        }

        private static int ResolveFromSettings(string virtualDjRoot)
        {
            if (string.IsNullOrWhiteSpace(virtualDjRoot))
            {
                return 0;
            }

            var settingsPath = Path.Combine(virtualDjRoot, "settings.xml");
            if (!File.Exists(settingsPath))
            {
                return 0;
            }

            try
            {
                var document = new XmlDocument { XmlResolver = null };
                document.Load(settingsPath);

                var variables = ReadElement(document, "VDJScriptGlobalVariables");
                if (variables.IndexOf("$4decks=1", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return 4;
                }

                if (variables.IndexOf("$4decks=0", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return 2;
                }

                var skin = ReadElement(document, "skin");
                return skin.IndexOf("4", StringComparison.OrdinalIgnoreCase) >= 0 ? 4 : 0;
            }
            catch (IOException)
            {
                return 0;
            }
            catch (UnauthorizedAccessException)
            {
                return 0;
            }
            catch (XmlException)
            {
                return 0;
            }
        }

        private static string ReadElement(XmlDocument document, string elementName)
        {
            if (document == null)
            {
                return string.Empty;
            }

            var node = document.SelectSingleNode("//*[local-name()='" + elementName + "']");
            return node == null ? string.Empty : node.InnerText ?? string.Empty;
        }
    }
}
